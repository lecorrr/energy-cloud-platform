using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Options;

namespace EnergyCloud.Notifier.Pacing;

/// <summary>
/// Who of the API's instances answers right now. The cluster's own list is not enough: the instances of a machine that
/// died stay on it for almost a minute, and one that has too much to do looks like every other.
/// </summary>
internal sealed class ApiInstances(IOptions<PaceOptions> options) : IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(1) };

    public void Dispose() => _http.Dispose();

    public async Task<int> CountAnswering(CancellationToken cancel)
    {
        try
        {
            var host = new Uri(options.Value.Api).DnsSafeHost;
            return await CountAnswering(await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, cancel), cancel);
        }
        catch (SocketException)
        {
            // No instance has an address, or the lookup itself is away. Either way nobody should be told now.
            return 0;
        }
    }

    internal async Task<int> CountAnswering(IReadOnlyCollection<IPAddress> instances, CancellationToken cancel) =>
        (await Task.WhenAll(instances.Select(instance => IsReady(instance, cancel)))).Count(ready => ready);

    private async Task<bool> IsReady(IPAddress instance, CancellationToken cancel)
    {
        var address = new UriBuilder(options.Value.Api) { Host = $"{instance}", Path = "/health/ready" }.Uri;
        try
        {
            using var response = await _http.GetAsync(address, cancel);
            return response.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !cancel.IsCancellationRequested)
        {
            return false;
        }
    }
}
