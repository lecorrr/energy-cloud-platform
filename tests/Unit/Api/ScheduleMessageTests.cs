using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using EnergyCloud.Api.Schedules;
using EnergyCloud.Common;

namespace EnergyCloud.Unit.Api;

public sealed class ScheduleMessageTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 29, 18, 0, 0, TimeSpan.FromHours(2));

    [Fact]
    public void A_schedule_holds_the_outages_of_every_queue()
    {
        var message = Parse(Schedule("2026-12-30", ("3.1", "08:00", "11:30"), ("3.1", "11:30", "13:00"), ("6.2", "20:00", "21:00")));

        Assert.Equal(new DateOnly(2026, 12, 30), message.Day);
        Assert.Equal(_now, message.IssuedAt);
        Assert.Equal(["3.1", "3.1", "6.2"], message.Outages.Select(outage => outage.Queue));
        Assert.Equal(At("2026-12-30T08:00"), message.Outages[0].Outage.From);
        Assert.Equal(At("2026-12-30T21:00"), message.Outages[2].Outage.To);
    }

    [Fact]
    public void An_outage_can_take_the_whole_day()
    {
        var schedule = Schedule("2026-12-30");
        schedule["queues"]!["1.1"] = Outages(("2026-12-30T00:00:00+02:00", "2026-12-31T00:00:00+02:00"));

        Assert.Single(Parse(schedule).Outages);
    }

    [Fact]
    public void The_day_when_the_clocks_change_has_25_hours()
    {
        var schedule = Schedule("2027-10-31");
        schedule["issuedAt"] = "2027-10-30T18:00:00+03:00";
        schedule["queues"]!["1.1"] = Outages(("2027-10-31T00:00:00+03:00", "2027-11-01T00:00:00+02:00"));

        var outage = Assert.Single(Parse(schedule, new(2027, 10, 30, 18, 0, 0, TimeSpan.FromHours(3))).Outages).Outage;

        Assert.Equal(TimeSpan.FromHours(25), outage.To - outage.From);
    }

    [Theory]
    [InlineData("2026-12-28")]
    [InlineData("2027-01-05")]
    public void A_schedule_is_for_yesterday_to_a_week_ahead(string day) => Parse(Schedule(day));

    [Theory]
    [InlineData("2026-12-27")]
    [InlineData("2027-01-06")]
    public void Any_other_day_is_refused(string day) => Refused(Schedule(day), $"{day} is not a day");

    [Fact]
    public void A_schedule_from_the_future_is_refused()
    {
        var schedule = Schedule("2026-12-30");
        schedule["issuedAt"] = "2026-12-29T18:05:01+02:00";

        Refused(schedule, "issued in the future");
    }

    [Fact]
    public void A_missing_queue_is_refused()
    {
        var schedule = Schedule("2026-12-30");
        schedule["queues"]!.AsObject().Remove("4.2");

        Refused(schedule, "exactly the queues");
    }

    [Fact]
    public void An_unknown_queue_is_refused()
    {
        var schedule = Schedule("2026-12-30");
        schedule["queues"]!["7.1"] = new JsonArray();

        Refused(schedule, "exactly the queues");
    }

    [Theory]
    [InlineData("2026-12-29T23:30:00+02:00", "2026-12-30T01:00:00+02:00", "begins before the day")]
    [InlineData("2026-12-30T23:00:00+02:00", "2026-12-31T00:30:00+02:00", "ends after the day")]
    [InlineData("2026-12-30T10:00:00+02:00", "2026-12-30T09:00:00+02:00", "ends before it begins")]
    [InlineData("2026-12-30T10:00:00+02:00", "2026-12-30T10:00:00+02:00", "ends before it begins")]
    public void An_outage_outside_its_day_is_refused(string from, string to, string problem)
    {
        var schedule = Schedule("2026-12-30");
        schedule["queues"]!["1.1"] = Outages((from, to));

        Refused(schedule, problem);
    }

    [Fact]
    public void Outages_that_overlap_are_refused() =>
        Refused(Schedule("2026-12-30", ("3.1", "08:00", "11:30"), ("3.1", "11:00", "13:00")), "the last outage ends");

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"day": "tomorrow"}""")]
    public void Anything_else_is_refused(string text) =>
        Assert.Throws<InvalidScheduleException>(() => ScheduleMessage.Parse(Encoding.UTF8.GetBytes(text), _now));

    private static void Refused(JsonNode schedule, string problem) =>
        Assert.Contains(problem, Assert.Throws<InvalidScheduleException>(() => Parse(schedule)).Message, StringComparison.Ordinal);

    private static ScheduleMessage Parse(JsonNode schedule, DateTimeOffset? now = null) =>
        ScheduleMessage.Parse(JsonSerializer.SerializeToUtf8Bytes(schedule), now ?? _now);

    private static JsonObject Schedule(string day, params (string Queue, string From, string To)[] outages) => new JsonObject
    {
        ["day"] = day,
        ["issuedAt"] = $"{_now:O}",
        ["queues"] = new JsonObject(OutageQueues.All.Select(queue => KeyValuePair.Create(queue, (JsonNode?)Outages(
            [.. outages.Where(outage => outage.Queue == queue).Select(outage => ($"{day}T{outage.From}+02:00", $"{day}T{outage.To}+02:00"))])))),
    };

    private static JsonArray Outages(params (string From, string To)[] outages) =>
        new([.. outages.Select(outage => new JsonObject { ["from"] = outage.From, ["to"] = outage.To })]);

    private static DateTimeOffset At(string time) => DateTimeOffset.Parse($"{time}+02:00", null);
}
