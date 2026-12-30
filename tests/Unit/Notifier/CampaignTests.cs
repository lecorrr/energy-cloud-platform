using EnergyCloud.Common;
using EnergyCloud.Notifier.Campaigns;

namespace EnergyCloud.Unit.Notifier;

public sealed class CampaignTests
{
    private static readonly DateOnly _day = new(2026, 12, 30);

    [Fact]
    public void The_text_holds_the_hours_so_that_nobody_has_to_open_the_app()
    {
        var campaign = Tomorrow(("3.1", 0, 4), ("3.1", 8, 11.5), ("3.1", 20, 24), ("3.2", 4, 8));

        Assert.Equal("30.12 без світла: 00:00-04:00, 08:00-11:30, 20:00-24:00", campaign.Text("3.1"));
        Assert.Equal("30.12 без світла: 04:00-08:00", campaign.Text("3.2"));
    }

    [Fact]
    public void A_day_without_outages_is_news_too() => Assert.Equal("30.12 світло буде весь день", Tomorrow().Text("3.1"));

    private static Campaign Tomorrow(params (string Queue, double From, double To)[] outages) => new(
        1, _day, 100, 0, outages.ToLookup(outage => outage.Queue, outage => new Outage(
            _day.StartInKyiv().AddHours(outage.From).ToUniversalTime(), _day.StartInKyiv().AddHours(outage.To).ToUniversalTime())));
}
