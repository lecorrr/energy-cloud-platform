using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EnergyCloud.Api.Schedules;
using EnergyCloud.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EnergyCloud.Integration.Api;

/// <summary>The API as it runs in a cluster, with the key of the grid operator in the test's hands.</summary>
internal sealed class ApiHost : WebApplicationFactory<ScheduleKeeper>
{
    private static readonly byte[] _operatorSecret = RandomNumberGenerator.GetBytes(24);

    private readonly DatabaseOptions _database;
    private readonly TestLog _log = new(TestContext.Current.TestOutputHelper!);

    public ApiHost(DatabaseOptions database)
    {
        _database = database;
        UseKestrel();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Production);
        builder.ConfigureLogging(logging => logging.ClearProviders().AddProvider(_log));
        var settings = new Dictionary<string, string>
        {
            ["Database:Host"] = _database.Host,
            ["Database:Port"] = $"{_database.Port}",
            ["Database:Name"] = _database.Name,
            ["Database:User"] = _database.User,
            ["Database:Password"] = _database.Password,
            ["Database:TimeoutSeconds"] = $"{_database.TimeoutSeconds}",
            ["GridOperator:Secret"] = $"whsec_{Convert.ToBase64String(_operatorSecret)}",
            [WebHostDefaults.ServerUrlsKey] = "http://127.0.0.1:0",
        };
        foreach (var (name, value) in settings)
        {
            builder.UseSetting(name, value);
        }
    }

    /// <summary>Sends a schedule as the grid operator does.</summary>
    public async Task<HttpResponseMessage> Announce(
        DateOnly day, DateTimeOffset issuedAt, string? messageId = null, params (string Queue, int From, int To)[] outages)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(
            new
            {
                day,
                issuedAt,
                queues = OutageQueues.All.ToDictionary(queue => queue, queue => outages
                    .Where(outage => outage.Queue == queue)
                    .Select(outage => new Outage(day.StartInKyiv().AddHours(outage.From), day.StartInKyiv().AddHours(outage.To)))),
            },
            JsonSerializerOptions.Web);
        return await SendSigned(messageId ?? $"{Guid.NewGuid()}", body, body);
    }

    public async Task<HttpResponseMessage> SendSigned(string messageId, byte[] signedBody, byte[] body)
    {
        var sentAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signed = Encoding.UTF8.GetBytes($"{messageId}.{sentAt}.").Concat(signedBody).ToArray();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/schedules") { Content = new ByteArrayContent(body) };
        request.Headers.Add("webhook-id", messageId);
        request.Headers.Add("webhook-timestamp", $"{sentAt}");
        request.Headers.Add("webhook-signature", $"v1,{Convert.ToBase64String(HMACSHA256.HashData(_operatorSecret, signed))}");
        return await CreateClient().SendAsync(request);
    }

    public static async Task<JsonElement> Json(HttpResponseMessage response) =>
        await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
}
