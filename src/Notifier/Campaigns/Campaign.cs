using EnergyCloud.Common;

namespace EnergyCloud.Notifier.Campaigns;

internal sealed record Campaign(
    long Version, DateOnly Day, int Phones, long LastPhone, ILookup<string, Outage> Outages)
{
    /// <summary>What the customers of a queue read on the locked screen, without opening the app.</summary>
    public string Text(string queue)
    {
        var hours = Outages[queue].Select(outage => $"{Hour(outage.From)}-{EndHour(outage.To)}").ToList();
        return hours.Count == 0 ? $"{Day:dd.MM} світло буде весь день" : $"{Day:dd.MM} без світла: {string.Join(", ", hours)}";
    }

    private static string Hour(DateTimeOffset moment) => $"{moment.InKyiv():HH:mm}";

    private string EndHour(DateTimeOffset moment) => moment.DayInKyiv() > Day ? "24:00" : Hour(moment);
}

internal sealed record Phone(long Id, string Token, string Queue);
