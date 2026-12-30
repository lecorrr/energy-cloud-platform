namespace EnergyCloud.Integration.Notifier;

/// <summary>A clock on which a second is over in a few milliseconds. The date stays the real one.</summary>
internal sealed class FastTime(int secondMs) : TimeProvider
{
    private readonly int _speed = 1000 / secondMs;

    public override long GetTimestamp() => base.GetTimestamp() * _speed;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        base.CreateTimer(callback, state, Shorter(dueTime), Shorter(period));

    private TimeSpan Shorter(TimeSpan time) => time == Timeout.InfiniteTimeSpan ? time : time / _speed;
}
