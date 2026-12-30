using EnergyCloud.Common;

namespace EnergyCloud.Api.Schedules;

/// <summary>Keeps the board of this instance up to date.</summary>
internal sealed class ScheduleKeeper(
    IScheduleStore store, Readiness readiness, TimeProvider time, ILogger<ScheduleKeeper> logger) : BackgroundService
{
    private static readonly TimeSpan _betweenReads = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _gathering = TimeSpan.FromMilliseconds(50);

    private readonly Lock _gate = new();
    private Task<ScheduleBoard>? _nextRead;
    private volatile ScheduleBoard _board = ScheduleBoard.Empty;

    /// <summary>
    /// A board that knows at least this version, because the customer was told about it. If this instance has not seen
    /// it yet, it looks once. The answer is still older only if there is no such version.
    /// </summary>
    public async ValueTask<ScheduleBoard> AtLeast(long version, CancellationToken cancel)
    {
        var board = _board;
        return board.Version >= version ? board : await NextRead().WaitAsync(cancel);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await NextRead();
                readiness.Set();
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                logger.LogWarning("Kept schedule version {Version}: {Problem}", _board.Version, e.Message);
            }
            await Task.Delay(_betweenReads, time, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    /// <summary>A read that has not begun yet. Everybody who asks until it does gets the same one.</summary>
    private Task<ScheduleBoard> NextRead()
    {
        lock (_gate)
        {
            return _nextRead ??= Read();
        }
    }

    private async Task<ScheduleBoard> Read()
    {
        await Task.Delay(_gathering, time);
        lock (_gate)
        {
            _nextRead = null;
        }
        var read = await store.ReadCurrent(time.GetUtcNow().DayInKyiv());
        lock (_gate)
        {
            // Two reads can overtake each other. What a customer has seen is never taken back.
            if (read.Version >= _board.Version)
            {
                _board = read;
            }
            return _board;
        }
    }
}
