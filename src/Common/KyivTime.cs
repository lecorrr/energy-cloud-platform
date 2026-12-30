namespace EnergyCloud.Common;

/// <summary>Days and hours as they are on the customers' clocks.</summary>
public static class KyivTime
{
    private static readonly TimeZoneInfo _zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

    public static DateTimeOffset InKyiv(this DateTimeOffset moment) => TimeZoneInfo.ConvertTime(moment, _zone);

    public static DateOnly DayInKyiv(this DateTimeOffset moment) => DateOnly.FromDateTime(moment.InKyiv().DateTime);

    /// <summary>The first moment of a day. On two days of the year the next one is not 24 hours later.</summary>
    public static DateTimeOffset StartInKyiv(this DateOnly day)
    {
        var midnight = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(midnight, _zone.GetUtcOffset(midnight));
    }
}
