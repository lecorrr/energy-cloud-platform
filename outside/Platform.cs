using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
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

    // A phone has a connection of its own and asks twice. This is a single program, which cannot make that many, so ten
    // requests share one. Each ends at random, as phones come and go. With a fixed lifetime thousands would end at the
    // same moment, and come back together. The next one looks up all addresses of the platform again.
    private const int RequestsPerConnection = 10;

    private readonly JsonWebTokenHandler _tokens = new();
    private readonly SigningCredentials _key = new(new ECDsaSecurityKey(ReadKey(options.Value.TokenKey)), SecurityAlgorithms.EcdsaSha256);
    private readonly HttpClient _http = new(new SocketsHttpHandler
    {
        ConnectCallback = (context, cancel) => Connect(options.Value.PlatformAddress, context.DnsEndPoint.Port, cancel),
        SslOptions = new() { CertificateChainPolicy = Trust(options.Value.PlatformAuthority) },
        // It would look for a name that only the two lines above know.
        UseProxy = false,
        // Whoever has put the phone away does not come back on the same connection.
        PooledConnectionIdleTimeout = TimeSpan.FromSeconds(15),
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

    /// <summary>Customer number n of scripts/customers.sql.</summary>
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
                message.Headers.ConnectionClose = Random.Shared.Next(RequestsPerConnection) == 0;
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

    private static async ValueTask<Stream> Connect(string address, int port, CancellationToken cancel)
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(address, port, cancel);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static X509ChainPolicy Trust(string authority) => new()
    {
        TrustMode = X509ChainTrustMode.CustomRootTrust,
        CustomTrustStore = { X509Certificate2.CreateFromPem(authority) },
        // An authority that has lost its key cannot take anything back.
        RevocationMode = X509RevocationMode.NoCheck,
    };

    private static ECDsa ReadKey(string pem)
    {
        var key = ECDsa.Create();
        key.ImportFromPem(pem);
        return key;
    }
}
