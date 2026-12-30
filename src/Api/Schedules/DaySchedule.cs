using EnergyCloud.Common;

namespace EnergyCloud.Api.Schedules;

/// <summary>What the grid operator said about one day. A queue that is not in it has power all day.</summary>
internal sealed record DaySchedule(DateOnly Day, long Version, DateTimeOffset IssuedAt, ILookup<string, Outage> Outages);
