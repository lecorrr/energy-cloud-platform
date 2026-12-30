using EnergyCloud.Api.Schedules;
using EnergyCloud.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace EnergyCloud.Unit.Api;

public sealed class ScheduleKeeperTests : IDisposable
{
    private static readonly TimeSpan _soon = TimeSpan.FromSeconds(10);

    private readonly FakeTimeProvider _time = new();
    private readonly Store _store = new();
    private readonly Readiness _readiness = new();
    private readonly ScheduleKeeper _keeper;

    public ScheduleKeeperTests() => _keeper = new(_store, _readiness, _time, NullLogger<ScheduleKeeper>.Instance);

    public void Dispose() => _keeper.Dispose();

    [Fact]
    public async Task An_instance_is_ready_after_the_first_read()
    {
        _store.Fails = true;
        await _keeper.StartAsync(TestContext.Current.CancellationToken);
        await Reads(1);
        Assert.False(_readiness.IsReady);

        _store.Fails = false;
        await Reads(2);
        await Until(() => _readiness.IsReady);
    }

    [Fact]
    public async Task A_version_that_is_known_is_answered_from_memory()
    {
        await Ask(0);

        Assert.Equal(0, _store.Reads);
    }

    [Fact]
    public async Task Everybody_who_asks_for_a_new_version_shares_one_read()
    {
        _store.Version = 7;
        var asked = Enumerable.Range(0, 100).Select(_ => Ask(7)).ToList();

        await Reads(1);
        var boards = await Task.WhenAll(asked).WaitAsync(_soon, TestContext.Current.CancellationToken);

        Assert.All(boards, board => Assert.Equal(7, board.Version));
        Assert.Equal(1, _store.Reads);
    }

    [Fact]
    public async Task A_read_that_has_begun_is_not_shared_because_it_may_have_missed_the_version()
    {
        _store.Holds = new TaskCompletionSource();
        var first = Ask(1);
        await Reads(1);

        _store.Version = 1;
        var second = Ask(1);
        await Reads(2);
        _store.Holds.SetResult();

        Assert.Equal(1, (await second.WaitAsync(_soon, TestContext.Current.CancellationToken)).Version);
        await first.WaitAsync(_soon, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task What_was_shown_once_is_not_taken_back()
    {
        _store.Version = 7;
        var asked = Ask(7);
        await Reads(1);
        await asked.WaitAsync(_soon, TestContext.Current.CancellationToken);

        _store.Version = 6;
        var unknown = Ask(8);
        await Reads(2);

        Assert.Equal(7, (await unknown.WaitAsync(_soon, TestContext.Current.CancellationToken)).Version);
    }

    [Fact]
    public async Task Whoever_waits_is_told_when_the_database_is_away()
    {
        _store.Fails = true;
        var asked = Ask(7);
        await Reads(1);

        await Assert.ThrowsAsync<TimeoutException>(() => asked.WaitAsync(_soon, TestContext.Current.CancellationToken));
    }

    private Task<ScheduleBoard> Ask(long version) =>
        _keeper.AtLeast(version, TestContext.Current.CancellationToken).AsTask();

    private Task Reads(int count) => Until(() => _store.Reads >= count);

    /// <summary>Lets the keeper's clock run until something has happened.</summary>
    private async Task Until(Func<bool> happened)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(_soon);
        while (!happened())
        {
            _time.Advance(TimeSpan.FromMilliseconds(25));
            await Task.Delay(1, deadline.Token);
        }
    }

    private sealed class Store : IScheduleStore
    {
        private int _reads;

        public int Reads => _reads;

        public long Version { get; set; }

        public bool Fails { get; set; }

        public TaskCompletionSource? Holds { get; set; }

        public async Task<ScheduleBoard> ReadCurrent(DateOnly from)
        {
            var version = Version;
            Interlocked.Increment(ref _reads);
            if (Holds is { } holds)
            {
                await holds.Task;
            }
            return Fails ? throw new TimeoutException("The database is away") : new ScheduleBoard(version, []);
        }

        public Task<StoredSchedule> Add(string messageId, ScheduleMessage message, CancellationToken cancel) =>
            throw new NotSupportedException();
    }
}
