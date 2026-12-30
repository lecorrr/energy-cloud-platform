using System.Text.Json;
using EnergyCloud.Common;

namespace EnergyCloud.Api.Schedules;

internal sealed class InvalidScheduleException(string message, Exception? cause = null) : Exception(message, cause);

/// <summary>A schedule as the grid operator sends it, checked.</summary>
internal sealed class ScheduleMessage
{
    private static readonly TimeSpan _clocksDiffer = TimeSpan.FromMinutes(5);
    private const int DaysAhead = 7;

    private ScheduleMessage(Content content) => (Day, IssuedAt, Outages) = (
        content.Day,
        content.IssuedAt,
        [.. content.Queues.SelectMany(queue => queue.Value.Select(outage => (queue.Key, outage)))]);

    public DateOnly Day { get; }

    public DateTimeOffset IssuedAt { get; }

    public IReadOnlyList<(string Queue, Outage Outage)> Outages { get; }

    public static ScheduleMessage Parse(ReadOnlySpan<byte> json, DateTimeOffset now)
    {
        Content content;
        try
        {
            content = JsonSerializer.Deserialize<Content>(json, JsonSerializerOptions.Web)
                ?? throw new InvalidScheduleException("The message is empty");
        }
        catch (JsonException e)
        {
            throw new InvalidScheduleException($"The message cannot be read: {e.Message}", e);
        }

        var today = now.DayInKyiv();
        Require(content.Day >= today.AddDays(-1) && content.Day <= today.AddDays(DaysAhead),
            $"{content.Day:yyyy-MM-dd} is not a day that can be announced on {today:yyyy-MM-dd}");
        // One time in the future would make every correct schedule after it look outdated.
        Require(content.IssuedAt <= now + _clocksDiffer, $"The schedule was issued in the future, {content.IssuedAt:O}");
        // A queue that is left out by mistake would read as "power all day".
        Require(content.Queues.Keys.Order().SequenceEqual(OutageQueues.All),
            $"A schedule names exactly the queues {string.Join(", ", OutageQueues.All)}");
        foreach (var (queue, outages) in content.Queues)
        {
            CheckOutages(queue, outages, content.Day);
        }
        return new ScheduleMessage(content);
    }

    private static void CheckOutages(string queue, List<Outage> outages, DateOnly day)
    {
        var free = day.StartInKyiv();
        foreach (var (from, to) in outages)
        {
            Require(from >= free, $"Queue {queue}: the outage from {from:O} begins before the day or the last outage ends");
            Require(to > from, $"Queue {queue}: the outage from {from:O} ends before it begins");
            free = to;
        }
        Require(free <= day.AddDays(1).StartInKyiv(), $"Queue {queue}: the last outage ends after the day");
    }

    private static void Require(bool rule, string problem)
    {
        if (!rule)
        {
            throw new InvalidScheduleException(problem);
        }
    }

    private sealed record Content
    {
        public required DateOnly Day { get; init; }

        public required DateTimeOffset IssuedAt { get; init; }

        public required Dictionary<string, List<Outage>> Queues { get; init; }
    }
}
