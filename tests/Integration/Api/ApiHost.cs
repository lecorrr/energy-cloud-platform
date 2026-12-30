using System.Net.Http.Headers;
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
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace EnergyCloud.Integration.Api;

/// <summary>The API as it runs in a cluster, with the keys of the issuer and of the grid operator in the test's hands.</summary>
internal sealed class ApiHost : WebApplicationFactory<ScheduleKeeper>
{
    private const string Issuer = "https://login.test";
    private const string Audience = "app";
    private static readonly byte[] _operatorSecret = RandomNumberGenerator.GetBytes(24);
    private static readonly ECDsa _issuerKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    private readonly DatabaseOptions _database;
    private readonly int _requestsAtOnce;
    private readonly TestLog _log = new(TestContext.Current.TestOutputHelper!);

    public ApiHost(DatabaseOptions database, int requestsAtOnce = 100)
    {
        (_database, _requestsAtOnce) = (database, requestsAtOnce);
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
            ["Load:RequestsAtOnce"] = $"{_requestsAtOnce}",
            ["Tokens:Issuer"] = Issuer,
            ["Tokens:Audience"] = Audience,
            ["Tokens:PublicKey"] = _issuerKey.ExportSubjectPublicKeyInfoPem(),
            [WebHostDefaults.ServerUrlsKey] = "http://127.0.0.1:0",
        };
        foreach (var (name, value) in settings)
        {
            builder.UseSetting(name, value);
        }
    }

    public static string Token(
        Guid customer, string issuer = Issuer, string audience = Audience, SigningCredentials? key = null, int validMinutes = 5)
    {
        var now = DateTime.UtcNow;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Claims = new Dictionary<string, object> { ["sub"] = customer.ToString() },
            NotBefore = now.AddHours(-1),
            IssuedAt = now.AddHours(-1),
            Expires = now.AddMinutes(validMinutes),
            SigningCredentials = key ?? new(new ECDsaSecurityKey(_issuerKey), SecurityAlgorithms.EcdsaSha256),
        });
    }

    public HttpClient ClientOf(Guid customer)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(customer));
        return client;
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
