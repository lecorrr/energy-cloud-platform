using System.Collections.Immutable;

namespace EnergyCloud.Common;

/// <summary>
/// When there is not enough power for everybody, the grid operator switches it off in turns. Every address is in one of
/// twelve queues, and a queue is off as a whole.
/// </summary>
public static class OutageQueues
{
    public static ImmutableArray<string> All { get; } =
        ["1.1", "1.2", "2.1", "2.2", "3.1", "3.2", "4.1", "4.2", "5.1", "5.2", "6.1", "6.2"];
}
