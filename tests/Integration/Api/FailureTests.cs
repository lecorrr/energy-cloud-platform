using System.Net;
using EnergyCloud.Common;
using EnergyCloud.Integration.Database;
using Npgsql;

namespace EnergyCloud.Integration.Api;

public sealed class FailureTests(Postgres server) : ApiTests(server)
{
    [Fact]
    public async Task Without_its_database_the_api_still_shows_the_schedule()
    {
        var tomorrow = DateTimeOffset.UtcNow.DayInKyiv().AddDays(1);
        var customer = await Database.AddCustomer();
        var client = Api.ClientOf(customer);
        await Api.Announce(tomorrow, DateTimeOffset.UtcNow, outages: ("3.1", 9, 12));
        var before = await client.GetStringAsync("/v1/outages/3.1?atLeast=1", Cancel);

        await Database.TakeAway();

        Assert.Equal(before, await client.GetStringAsync("/v1/outages/3.1?atLeast=1", Cancel));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready", Cancel)).StatusCode);
        foreach (var path in new[] { "/v1/account", "/v1/outages/3.1?atLeast=2" })
        {
            var answer = await client.GetAsync(path, Cancel);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, answer.StatusCode);
            Assert.Equal(TimeSpan.FromSeconds(2), answer.Headers.RetryAfter?.Delta);
        }
    }

    [Fact]
    public async Task An_instance_that_has_never_seen_the_database_gets_no_requests()
    {
        await Database.TakeAway();

        var answer = await Api.CreateClient().GetAsync("/health/ready", Cancel);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, answer.StatusCode);
    }

    [Fact]
    public async Task More_requests_than_an_instance_can_work_on_are_refused_at_once()
    {
        await using var api = new ApiHost(Database.Options("api"), requestsAtOnce: 1);
        var client = api.ClientOf(await Database.AddCustomer());
        var busy = await KeepAccountsWaiting();

        var first = client.GetAsync("/v1/account", Cancel);
        await Task.Delay(300, Cancel);
        var second = await client.GetAsync("/v1/account", Cancel);
        var health = await client.GetAsync("/health/live", Cancel);
        await busy.DisposeAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, second.StatusCode);
        Assert.NotNull(second.Headers.RetryAfter);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await first).StatusCode);
    }

    [Fact]
    public async Task Everybody_who_waits_for_the_database_leaves_room_for_the_others()
    {
        await using var api = new ApiHost(Database.Options("api"), requestsAtOnce: 10);
        var client = api.ClientOf(await Database.AddCustomer());
        var busy = await KeepAccountsWaiting();

        var accounts = Enumerable.Range(0, 20).Select(_ => client.GetAsync("/v1/account", Cancel)).ToList();
        await Task.Delay(300, Cancel);
        var outages = await client.GetAsync("/v1/outages/1.1", Cancel);
        await busy.DisposeAsync();

        Assert.Equal(HttpStatusCode.OK, outages.StatusCode);
        Assert.Equal(6, (await Task.WhenAll(accounts)).Count(answer => answer.StatusCode == HttpStatusCode.OK));
    }

    /// <summary>Whoever asks for an account waits until this is disposed of.</summary>
    private async Task<IAsyncDisposable> KeepAccountsWaiting()
    {
        var connection = await Database.Connect();
        await using var command = new NpgsqlCommand("begin; lock table customers", connection);
        await command.ExecuteNonQueryAsync(Cancel);
        return connection;
    }
}
