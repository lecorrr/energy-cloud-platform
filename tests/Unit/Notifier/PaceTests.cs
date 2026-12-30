using System.Net;
using System.Net.Sockets;
using EnergyCloud.Notifier.Pacing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EnergyCloud.Unit.Notifier;

public sealed class PaceTests : IAsyncLifetime
{
    private static readonly IPAddress _well = IPAddress.Parse("127.0.0.1");
    private static readonly IPAddress _starting = IPAddress.Parse("127.0.0.2");
    private static readonly IPAddress _overloaded = IPAddress.Parse("127.0.0.3");
    private static readonly IPAddress _gone = IPAddress.Parse("127.0.0.4");

    private readonly WebApplication _api = Api();
    private int _port;

    public async ValueTask InitializeAsync()
    {
        await _api.StartAsync();
        _port = new Uri(_api.Urls.First()).Port;
    }

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(6_000, 1)]
    [InlineData(6_001, 2)]
    [InlineData(60_000, 10)]
    public void There_are_enough_instances_to_tell_everybody_in_time(int phones, int pods) =>
        Assert.Equal(pods, Pace("localhost").PodsFor(phones));

    [Fact]
    public async Task The_phones_are_told_as_fast_as_the_instances_can_answer() =>
        Assert.Equal(100, await Pace("localhost").PhonesPerSecond(TestContext.Current.CancellationToken));

    [Fact]
    public async Task Nobody_is_told_while_there_is_no_instance() =>
        Assert.Equal(0, await Pace("nobody.invalid").PhonesPerSecond(TestContext.Current.CancellationToken));

    [Fact]
    public async Task Only_the_instances_that_answer_count()
    {
        using var instances = new ApiInstances(Settings("localhost"));

        Assert.Equal(1, await instances.CountAnswering([_well, _starting, _overloaded, _gone], TestContext.Current.CancellationToken));
    }

    private Pace Pace(string host) => new(Settings(host), new ApiInstances(Settings(host)), NullLogger<Pace>.Instance);

    // One instance answers 400 requests a second, a campaign may use half of them, and a phone asks twice: 100 phones.
    private IOptions<PaceOptions> Settings(string host) => Options.Create(new PaceOptions
    {
        Api = $"http://{host}:{_port}",
        RequestsPerSecondPerPod = 400,
        Share = 0.5,
        RequestsPerPhone = 2,
        Deadline = TimeSpan.FromMinutes(1),
    });

    private static WebApplication Api()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            var port = FreePort();
            foreach (var address in new[] { _well, _starting, _overloaded })
            {
                kestrel.Listen(address, port);
            }
        });
        var app = builder.Build();
        app.MapGet("/health/ready", async (HttpContext context) =>
        {
            if (_overloaded.Equals(context.Connection.LocalIpAddress))
            {
                await Task.Delay(TimeSpan.FromMinutes(1), context.RequestAborted);
            }
            return _starting.Equals(context.Connection.LocalIpAddress) ? Results.StatusCode(503) : Results.Ok();
        });
        return app;
    }

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Any, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }
}
