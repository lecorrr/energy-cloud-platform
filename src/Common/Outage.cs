namespace EnergyCloud.Common;

public readonly record struct Outage(DateTimeOffset From, DateTimeOffset To);
