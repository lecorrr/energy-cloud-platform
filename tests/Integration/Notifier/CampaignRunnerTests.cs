using EnergyCloud.Common;
using EnergyCloud.Integration.Database;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace EnergyCloud.Integration.Notifier;

public sealed class CampaignRunnerTests(Postgres server) : IAsyncLifetime
{
    private static readonly DateOnly _tomorrow = DateTimeOffset.UtcNow.DayInKyiv().AddDays(1);

    private readonly FakePushService _push = new();
    private TestDatabase? _database;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private TestDatabase Database => _database!;

    public async ValueTask InitializeAsync()
    {
        _database = await TestDatabase.Create(server);
        await _push.Start();
    }

    public async ValueTask DisposeAsync()
    {
        await _push.DisposeAsync();
        await Database.DisposeAsync();
    }

    [Fact]
    public async Task The_first_schedule_of_a_day_is_for_everybody()
    {
        var one = await Database.AddCustomer("3.1", phones: 2);
        var other = await Database.AddCustomer("4.2", phones: 1);
        var version = await Schedule(_tomorrow, ("3.1", 8, 12));

        await using var notifier = Start();
        await Done(version);

        Assert.Equal(new[] { $"{one}-1", $"{one}-2", $"{other}-1" }.Order(), Told(version));
        Assert.Equal($"{_tomorrow:dd.MM} без світла: 08:00-12:00", _push.Accepted.First(message => message.Token == $"{one}-1").Text);
        Assert.Equal($"{_tomorrow:dd.MM} світло буде весь день", _push.Accepted.First(message => message.Token == $"{other}-1").Text);
    }

    [Fact]
    public async Task After_that_only_those_are_told_for_whom_something_changed()
    {
        var changed = await Database.AddCustomer("3.1", phones: 1);
        await Database.AddCustomer("4.2", phones: 1);
        await using var notifier = Start();
        await Done(await Schedule(_tomorrow, ("3.1", 8, 12), ("4.2", 8, 12)));

        // For 4.2 the hours are the same, only written in two parts.
        var second = await Schedule(_tomorrow, ("3.1", 8, 13), ("4.2", 8, 10), ("4.2", 10, 12));
        await Done(second);
        var third = await Schedule(_tomorrow, ("3.1", 8, 13), ("4.2", 8, 12));
        await Done(third);

        Assert.Equal([$"{changed}-1"], Told(second));
        Assert.Empty(Told(third));
    }

    [Fact]
    public async Task Whoever_was_told_an_abandoned_schedule_is_told_again_even_if_the_new_one_is_like_the_first()
    {
        var customer = await Database.AddCustomer("3.1", phones: 3);
        await Database.AddCustomer("4.2", phones: 1);
        await using var notifier = Start(phonesPerSecond: 1);
        await Done(await Schedule(_tomorrow, ("3.1", 8, 12)));

        var abandoned = await Schedule(_tomorrow, ("3.1", 14, 18));
        await Until(() => Told(abandoned).Count > 0);
        var last = await Schedule(_tomorrow, ("3.1", 8, 12));
        await Done(last);

        Assert.Equal("superseded", await State(abandoned));
        Assert.Equal([$"{customer}-1", $"{customer}-2", $"{customer}-3"], Told(last));
    }

    [Fact]
    public async Task A_change_for_today_goes_before_tomorrow()
    {
        await Database.AddCustomer("3.1", phones: 20);
        await using var notifier = Start(phonesPerSecond: 1);
        var tomorrow = await Schedule(_tomorrow, ("3.1", 8, 12));
        await Until(() => Told(tomorrow).Count > 0);

        var today = await Schedule(_tomorrow.AddDays(-1), ("3.1", 20, 24));
        await Done(today);
        var toldBefore = Told(tomorrow).Count;
        await Done(tomorrow);

        Assert.InRange(toldBefore, 1, 19);
        Assert.Equal(20, Told(tomorrow).Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(10)]
    public async Task Whenever_it_is_killed_nobody_is_left_out(int message)
    {
        const int Batch = 4;
        await Database.AddCustomer("3.1", phones: 10);
        _push.AfterAccepting = request => request == message
            ? Database.Run("select pg_terminate_backend(pid) from pg_stat_activity where application_name = 'notifier'")
            : Task.CompletedTask;

        await using var notifier = Start(phonesPerSecond: Batch);
        var version = await Schedule(_tomorrow, ("3.1", 8, 12));
        await Done(version);

        var told = _push.Accepted.Select(accepted => accepted.Token).ToList();
        Assert.Equal(10, told.Distinct().Count());
        Assert.InRange(told.Count, 10, 10 + Batch);
    }

    [Fact]
    public async Task Two_instances_do_not_tell_anybody_twice()
    {
        await Database.AddCustomer("3.1", phones: 50);
        var version = await Schedule(_tomorrow, ("3.1", 8, 12));

        await using var one = Start(phonesPerSecond: 5);
        await using var other = Start(phonesPerSecond: 5);
        await Done(version);

        Assert.Equal(50, _push.Accepted.Count);
        Assert.Equal(50, Told(version).Count);
    }

    [Fact]
    public async Task While_the_push_service_is_down_the_campaign_waits()
    {
        await Database.AddCustomer("3.1", phones: 10);
        _push.Answer = (request, _) => request <= 25 ? Results.StatusCode(503) : null;

        await using var notifier = Start();
        var version = await Schedule(_tomorrow, ("3.1", 8, 12));
        await Done(version);

        Assert.Equal(10, Told(version).Count);
    }

    [Fact]
    public async Task A_phone_without_the_app_is_forgotten()
    {
        var customer = await Database.AddCustomer("3.1", phones: 3);
        _push.Answer = (_, token) => token.EndsWith("-2", StringComparison.Ordinal)
            ? Results.Text(FakePushService.Unregistered, statusCode: 404)
            : null;

        await using var notifier = Start();
        await Done(await Schedule(_tomorrow, ("3.1", 8, 12)));

        Assert.Equal([$"{customer}-1", $"{customer}-3"], await Database.List<string>("select token from phones order by id"));
        Assert.Equal(2, await Database.One<int>("select told from campaigns"));
    }

    [Fact]
    public async Task A_wrong_address_of_the_push_service_costs_nobody_the_messages()
    {
        await Database.AddCustomer("3.1", phones: 3);
        _push.Answer = (request, _) => request <= 20 ? Results.NotFound() : null;

        await using var notifier = Start();
        var version = await Schedule(_tomorrow, ("3.1", 8, 12));
        await Done(version);

        Assert.Equal(3, Told(version).Count);
    }

    [Fact]
    public async Task One_refused_message_does_not_stop_the_others()
    {
        await Database.AddCustomer("3.1", phones: 3);
        _push.Answer = (_, token) => token.EndsWith("-2", StringComparison.Ordinal) ? Results.BadRequest() : null;

        await using var notifier = Start();
        var version = await Schedule(_tomorrow, ("3.1", 8, 12));
        await Done(version);

        Assert.Equal(2, Told(version).Count);
        Assert.Equal(3, await Database.One<long>("select count(*) from phones"));
    }

    [Fact]
    public async Task If_every_message_is_refused_the_instance_stops_instead_of_skipping_everybody()
    {
        await Database.AddCustomer("3.1", phones: 3);
        _push.Answer = (_, _) => Results.BadRequest();

        await using var notifier = Start();
        var version = await Schedule(_tomorrow, ("3.1", 8, 12));
        var stopping = notifier.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
        await Until(() => stopping.IsCancellationRequested);

        Assert.Equal("sending", await State(version));
        Assert.Equal(0, await Database.One<long>("select last_phone from campaigns"));
    }

    [Fact]
    public async Task Without_a_ready_api_nobody_is_told_but_the_instances_are_asked_for()
    {
        await Database.AddCustomer("3.1", phones: 25);
        await using var notifier = Start(phonesPerSecond: 1, apiUrl: "http://nobody.invalid");
        var version = await Schedule(_tomorrow, ("3.1", 8, 12));
        await Until(async () => await Campaigns() == 1);
        await Task.Delay(200, Cancel);

        Assert.Equal(0, _push.Requests);
        Assert.Equal("""{"pods":3}""", await notifier.CreateClient().GetStringAsync("/capacity", Cancel));
        Assert.Equal("sending", await State(version));
    }

    [Fact]
    public async Task Without_a_campaign_no_instances_are_asked_for()
    {
        await using var notifier = Start();

        Assert.Equal("""{"pods":0}""", await notifier.CreateClient().GetStringAsync("/capacity", Cancel));
    }

    [Fact]
    public async Task The_phones_are_told_no_faster_than_the_pace()
    {
        const int SecondMs = 100;
        await Database.AddCustomer("3.1", phones: 40);
        await using var notifier = Start(phonesPerSecond: 10, secondMs: SecondMs);
        await Done(await Schedule(_tomorrow, ("3.1", 8, 12)));

        // Four batches, one a second. The first can take a whole second, but two more have to pass until the last. The
        // timers may end a little early.
        Assert.InRange(_push.Accepted[^1].At - _push.Accepted[0].At, (2 * SecondMs) - 10, long.MaxValue);
    }

    private NotifierHost Start(int phonesPerSecond = 100, string? apiUrl = null, int secondMs = 10)
    {
        var notifier = new NotifierHost(
            Database.Options("notifier"), _push.Url, apiUrl ?? _push.Url, phonesPerSecond, secondMs);
        notifier.StartServer();
        return notifier;
    }

    private Task<long> Schedule(DateOnly day, params (string Queue, int From, int To)[] outages)
    {
        var starts = Array.ConvertAll(outages, outage => day.StartInKyiv().AddHours(outage.From).UtcDateTime);
        var ends = Array.ConvertAll(outages, outage => day.StartInKyiv().AddHours(outage.To).UtcDateTime);
        return Database.One<long>(
            """
            with added as (
                insert into schedules (message_id, day, issued_at) values (gen_random_uuid(), $1, now()) returning version
            ), filled as (
                insert into outages
                select version, queue, tstzrange(starts_at, ends_at)
                from added, unnest($2::text[], $3::timestamptz[], $4::timestamptz[]) o (queue, starts_at, ends_at)
            )
            select version from added
            """,
            day, Array.ConvertAll(outages, outage => outage.Queue), starts, ends);
    }

    private List<string> Told(long version) =>
        [.. _push.Accepted.Where(message => message.Version == version).Select(message => message.Token).Distinct().Order()];

    private Task Done(long version) => Until(async () => await Database.One<long>(
        "select count(*) from campaigns where version = $1 and state = 'done'", version) == 1);

    private Task<string> State(long version) => Database.One<string>("select state from campaigns where version = $1", version);

    private Task<long> Campaigns() => Database.One<long>("select count(*) from campaigns");

    private static Task Until(Func<bool> happened) => Until(() => Task.FromResult(happened()));

    private static async Task Until(Func<Task<bool>> happened)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        while (!await happened())
        {
            await Task.Delay(5, deadline.Token);
        }
    }
}
