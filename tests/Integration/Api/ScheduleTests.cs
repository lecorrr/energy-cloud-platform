using System.Net;
using System.Text;
using EnergyCloud.Common;
using EnergyCloud.Integration.Database;

namespace EnergyCloud.Integration.Api;

public sealed class ScheduleTests(Postgres server) : ApiTests(server)
{
    private static readonly DateTimeOffset _now = DateTimeOffset.UtcNow;
    private static readonly DateOnly _tomorrow = _now.DayInKyiv().AddDays(1);

    [Fact]
    public async Task A_late_message_with_an_older_schedule_is_not_the_current_one()
    {
        await Api.Announce(_tomorrow, _now, outages: ("3.1", 9, 12));

        var late = await ApiHost.Json(await Api.Announce(_tomorrow, _now.AddMinutes(-10), outages: ("3.1", 14, 16)));

        Assert.False(late.GetProperty("isCurrent").GetBoolean());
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
}
