using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EnergyCloud.Common;
using Microsoft.Extensions.Options;

namespace EnergyCloud.Outside;

/// <param name="Queues">Change only these. Without them every queue gets new hours.</param>
internal sealed record ScheduleOrder(DateOnly Day, string[]? Queues);

/// <summary>Decides when there is power, and tells the platform.</summary>
internal sealed class GridOperator(Platform platform, IOptions<OutsideOptions> options)
{
    private readonly ConcurrentDictionary<long, IReadOnlyDictionary<string, Outage[]>> _announced = new();
    private readonly byte[] _secret = Convert.FromBase64String(options.Value.OperatorSecret["whsec_".Length..]);

    public async Task<IResult> Announce(ScheduleOrder order, CancellationToken cancel)
    {
        var queues = new Dictionary<string, Outage[]>();
        foreach (var queue in OutageQueues.All)
        {
            var before = await OutagesNow(queue, order.Day);
            queues[queue] = order.Queues?.Contains(queue) == false ? before : Invent(order.Day, before);
        }
        var body = JsonSerializer.SerializeToUtf8Bytes(
            new { order.Day, IssuedAt = DateTimeOffset.UtcNow, Queues = queues }, JsonSerializerOptions.Web);
        var id = $"{Guid.NewGuid()}";
        using var response = await platform.Ask("schedule", () => Sign(id, body), tries: 20);
        if (response is not { IsSuccessStatusCode: true })
        {
            return Results.Problem($"The platform did not take the schedule: {response?.StatusCode}");
        }
        var stored = await response.Content.ReadFromJsonAsync<Stored>(cancel);
        _announced[stored!.Version] = queues;
        return Results.Ok(stored);
    }

    public bool IsWhatWeAnnounced(long version, string queue, Outage[] shown) =>
        _announced.TryGetValue(version, out var queues) && queues[queue].SequenceEqual(shown);

    private async Task<Outage[]> OutagesNow(string queue, DateOnly day)
    {
        var days = await platform.ShowOutages(queue, platform.LogIn(Platform.CustomerId(0)));
        return days?.FirstOrDefault(shown => shown.Day == day)?.Outages ?? [];
    }

    /// <summary>One to three outages of two to four hours. Never the hours from before, because nobody is told those again.</summary>
    private static Outage[] Invent(DateOnly day, Outage[] before)
    {
        var midnight = day.StartInKyiv();
        while (true)
        {
            var starts = Random.Shared.GetItems<int>([0, 4, 8, 12, 16, 20], Random.Shared.Next(1, 4)).Distinct().Order();
            Outage[] outages = [.. starts.Select(start =>
                new Outage(midnight.AddHours(start), midnight.AddHours(start + Random.Shared.Next(4, 9) / 2.0)))];
            if (!outages.SequenceEqual(before))
            {
                return outages;
            }
        }
    }

    private HttpRequestMessage Sign(string id, byte[] body)
    {
        var sentAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        byte[] signed = [.. Encoding.UTF8.GetBytes($"{id}.{sentAt}."), .. body];
        return new HttpRequestMessage(HttpMethod.Post, "/v1/schedules")
        {
            Content = new ByteArrayContent(body),
            Headers =
            {
                { "webhook-id", id },
                { "webhook-timestamp", $"{sentAt}" },
                { "webhook-signature", $"v1,{Convert.ToBase64String(HMACSHA256.HashData(_secret, signed))}" },
            },
        };
    }

    private sealed record Stored(long Version, bool IsCurrent);
}
