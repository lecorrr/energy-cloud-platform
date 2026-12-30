using System.Net;
using System.Text;
using System.Text.Json;
using EnergyCloud.Common;
using EnergyCloud.Integration.Database;

namespace EnergyCloud.Integration.Api;

public sealed class ScheduleTests(Postgres server) : ApiTests(server)
{
    private static readonly DateTimeOffset _now = DateTimeOffset.UtcNow;
    private static readonly DateOnly _today = _now.DayInKyiv();
    private static readonly DateOnly _tomorrow = _today.AddDays(1);

    [Fact]
    public async Task A_schedule_is_shown_to_whoever_was_told_about_it()
    {
        await Api.Announce(_today, _now, outages: ("3.1", 8, 12));
        var version = await Announce(_tomorrow, _now, ("3.1", 9, 12), ("3.1", 18, 24), ("3.2", 0, 4));

        var shown = await Show("3.1", version);

        Assert.Equal("3.1", shown.GetProperty("queue").GetString());
        Assert.Equal([$"{_today:yyyy-MM-dd} 08-12", $"{_tomorrow:yyyy-MM-dd} 09-12 18-00"], Days(shown));
        Assert.Equal([$"{_today:yyyy-MM-dd}", $"{_tomorrow:yyyy-MM-dd}"], Days(await Show("6.2", version)));
    }

    [Fact]
    public async Task A_late_message_with_an_older_schedule_changes_nothing()
    {
        await Announce(_tomorrow, _now, ("3.1", 9, 12));

        var late = await ApiHost.Json(await Api.Announce(_tomorrow, _now.AddMinutes(-10), outages: ("3.1", 14, 16)));

        Assert.False(late.GetProperty("isCurrent").GetBoolean());
        Assert.Equal([$"{_tomorrow:yyyy-MM-dd} 09-12"], Days(await Show("3.1", late.GetProperty("version").GetInt64())));
    }

    [Fact]
    public async Task A_message_that_arrives_twice_is_one_schedule()
    {
        var first = await ApiHost.Json(await Api.Announce(_tomorrow, _now, "the-same", ("3.1", 9, 12)));
        var second = await ApiHost.Json(await Api.Announce(_tomorrow, _now, "the-same", ("3.1", 9, 12)));

        Assert.Equal(first.GetRawText(), second.GetRawText());
        Assert.Equal(1, await Database.One<long>("select count(*) from schedules"));
        Assert.Equal(1, await Database.One<long>("select count(*) from outages"));
    }

    [Fact]
    public async Task Versions_become_visible_in_their_order()
    {
        await using var slow = await Database.Connect();
        await using var transaction = await slow.BeginTransactionAsync(Cancel);
        await using var command = slow.CreateCommand();
        command.CommandText = "select pg_advisory_xact_lock(1)";
        await command.ExecuteNonQueryAsync(Cancel);

        var waits = Api.Announce(_tomorrow, _now, outages: ("3.1", 9, 12));
        await Task.Delay(300, Cancel);
        Assert.False(waits.IsCompleted);

        await transaction.CommitAsync(Cancel);
        Assert.Equal(HttpStatusCode.OK, (await waits).StatusCode);
    }

    [Fact]
    public async Task A_version_that_does_not_exist_is_not_answered_with_another()
    {
        var version = await Announce(_tomorrow, _now, ("3.1", 9, 12));

        var answer = await Api.CreateClient().GetAsync($"/v1/outages/3.1?atLeast={version + 1}", Cancel);

        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
    }

    [Theory]
    [InlineData("7.1")]
    [InlineData("3")]
    public async Task An_unknown_queue_is_not_found(string queue) =>
        Assert.Equal(HttpStatusCode.NotFound, (await Api.CreateClient().GetAsync($"/v1/outages/{queue}", Cancel)).StatusCode);

    [Fact]
    public async Task Only_the_grid_operator_can_send_a_schedule()
    {
        var body = Encoding.UTF8.GetBytes("{}");

        var changed = await Api.SendSigned("id", signedBody: Encoding.UTF8.GetBytes("{ }"), body);
        var unsigned = await Api.CreateClient().PostAsync("/v1/schedules", new ByteArrayContent(body), Cancel);
        var signed = await Api.SendSigned("id", signedBody: body, body);

        Assert.Equal(HttpStatusCode.Unauthorized, changed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unsigned.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, signed.StatusCode);
    }

    private async Task<long> Announce(DateOnly day, DateTimeOffset issuedAt, params (string Queue, int From, int To)[] outages) =>
        (await ApiHost.Json(await Api.Announce(day, issuedAt, outages: outages))).GetProperty("version").GetInt64();

    private async Task<JsonElement> Show(string queue, long atLeast) =>
        await ApiHost.Json(await Api.CreateClient().GetAsync($"/v1/outages/{queue}?atLeast={atLeast}", Cancel));

    /// <summary>Each day as "2026-12-30 09-12 18-00".</summary>
    private static IEnumerable<string> Days(JsonElement shown) => shown.GetProperty("days").EnumerateArray().Select(day =>
        string.Join(' ', day.GetProperty("outages").EnumerateArray()
            .Select(outage => $"{Hour(outage, "from")}-{Hour(outage, "to")}")
            .Prepend(day.GetProperty("day").GetString())));

    private static string Hour(JsonElement outage, string end) => $"{outage.GetProperty(end).GetDateTimeOffset():HH}";
}
