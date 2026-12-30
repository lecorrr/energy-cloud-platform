using System.Net.Http.Headers;
using System.Security.Cryptography;
using EnergyCloud.Common;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace EnergyCloud.Outside;

/// <summary>The way to the platform, as an app or a partner takes it: through its public address, trying again.</summary>
internal sealed class Platform(IOptions<OutsideOptions> options, Report report) : IDisposable
{
    internal sealed record ShownDay(DateOnly Day, long Version, Outage[] Outages);

    private sealed record Shown(ShownDay[] Days);

    private readonly JsonWebTokenHandler _tokens = new();
    private readonly SigningCredentials _key = new(new ECDsaSecurityKey(ReadKey(options.Value.TokenKey)), SecurityAlgorithms.EcdsaSha256);
    private readonly HttpClient _http = new(new SocketsHttpHandler
    {
        // A load balancer in front of the nodes would spread the connections. Here the client looks up both nodes again.
        PooledConnectionLifetime = TimeSpan.FromSeconds(15),
        ConnectTimeout = TimeSpan.FromSeconds(2),
        // Phones have one each. This is a single program with a limited number of files, and .NET ends with the words
        // "Out of memory" when it has none left for a new thread. Whoever finds no free connection waits for one, and
        // the ten seconds below are running.
        MaxConnectionsPerServer = 5000,
    })
    {
        BaseAddress = new(options.Value.Platform),
        Timeout = TimeSpan.FromSeconds(10),
    };

    public void Dispose() => _http.Dispose();

    /// <summary>Customer number n of local/customers.sql.</summary>
    public static Guid CustomerId(int number) => Guid.Parse($"00000000-0000-4000-8000-{number:x12}");

    public AuthenticationHeaderValue LogIn(Guid customer) => new("Bearer", _tokens.CreateToken(new SecurityTokenDescriptor
    {
        Issuer = options.Value.TokenIssuer,
        Audience = options.Value.TokenAudience,
        Claims = new Dictionary<string, object> { ["sub"] = $"{customer}" },
        Expires = DateTime.UtcNow.AddMinutes(5),
        SigningCredentials = _key,
    }));

    /// <summary>
    /// The first answer that is not "try again", or null if there was none. The pauses double, and six tries last for
    /// about half a minute.
    /// </summary>
    /// <param name="what">What it is about, for the report.</param>
    public async Task<HttpResponseMessage?> Ask(string what, Func<HttpRequestMessage> request, int tries = 6)
    {
        for (var attempt = 1; ; attempt++)
        {
            var pause = TimeSpan.FromSeconds(Math.Min(Math.Pow(2, attempt - 1), 8));
            var started = TimeProvider.System.GetTimestamp();
            try
            {
                using var message = request();
                var response = await _http.SendAsync(message);
                report.Answered(what, TimeProvider.System.GetElapsedTime(started), (int)response.StatusCode);
                if ((int)response.StatusCode < 500)
                {
                    return response;
                }
                if (response.Headers.RetryAfter?.Delta is { } asked && asked > pause)
                {
                    pause = asked;
                }
                response.Dispose();
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                report.Answered(what, TimeProvider.System.GetElapsedTime(started), 0);
            }
            if (attempt == tries)
            {
                return null;
            }
            // Everybody who was refused in the same moment must not come back in the same moment.
            await Task.Delay(pause * (1 + Random.Shared.NextDouble()));
        }
    }

    /// <summary>What the app shows about a queue, for each day. Null if the platform did not answer.</summary>
    public async Task<ShownDay[]?> ShowOutages(string queue, AuthenticationHeaderValue login, string atLeast = "0")
    {
        using var response = await Ask("outages", () => Get($"/v1/outages/{queue}?atLeast={atLeast}", login));
        return response is { IsSuccessStatusCode: true } ? (await response.Content.ReadFromJsonAsync<Shown>())!.Days : null;
    }

    public static HttpRequestMessage Get(string path, AuthenticationHeaderValue login) =>
        new(HttpMethod.Get, path) { Headers = { Authorization = login } };

    private static ECDsa ReadKey(string pem)
    {
        var key = ECDsa.Create();
        key.ImportFromPem(pem);
        return key;
    }
}
