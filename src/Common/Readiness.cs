namespace EnergyCloud.Common;

/// <summary>
/// Whether this instance may get requests. It is about the instance and never about the database: with the database
/// away all instances would leave at once, and take along what they can still answer from memory.
/// </summary>
public sealed class Readiness
{
    private volatile bool _ready;

    public bool IsReady => _ready;

    public void Set() => _ready = true;
}
