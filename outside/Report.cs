using System.Collections.Concurrent;

namespace EnergyCloud.Outside;

/// <summary>What the customers noticed, counted from their side.</summary>
internal sealed class Report
{
    private readonly ConcurrentDictionary<string, int> _counts = new();
    private readonly ConcurrentDictionary<int, int> _requestsByMs = new();
    private readonly ConcurrentDictionary<int, int> _peopleByMs = new();

    public void Count(string what) => _counts.AddOrUpdate(what, 1, (_, count) => count + 1);

    /// <summary>One request, whatever came back. 0 if that was nothing.</summary>
    public void Answered(string what, TimeSpan took, int status)
    {
        Add(_requestsByMs, took);
        Count($"{what} {status}");
    }

    /// <summary>One person who opened the app, with everything that had to be asked again.</summary>
    public void Waited(TimeSpan time, string whatTheySaw)
    {
        Add(_peopleByMs, time);
        Count(whatTheySaw);
    }

    public object Show() => new { counts = _counts, requestsByMs = _requestsByMs, peopleByMs = _peopleByMs };

    private static void Add(ConcurrentDictionary<int, int> histogram, TimeSpan time) =>
        histogram.AddOrUpdate((int)Math.Ceiling(time.TotalMilliseconds), 1, (_, count) => count + 1);
}
