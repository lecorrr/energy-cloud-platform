using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using EnergyCloud.Common;

namespace EnergyCloud.Api.Schedules;

/// <summary>
/// The answers about today and the days after, one for each queue and ready to be sent. In the minutes after a push
/// everybody asks one of these twelve questions, so nobody should have to go to the database for them.
/// </summary>
internal sealed class ScheduleBoard
{
    private readonly FrozenDictionary<string, byte[]> _answers;

    public ScheduleBoard(long version, IReadOnlyCollection<DaySchedule> days)
    {
        Version = version;
        _answers = OutageQueues.All.ToFrozenDictionary(queue => queue, queue => Answer(queue, days));
    }

    public static ScheduleBoard Empty { get; } = new(0, []);

    /// <summary>Every schedule up to this version was taken into account.</summary>
    public long Version { get; }

    public bool TryAnswer(string queue, [NotNullWhen(true)] out byte[]? answer) => _answers.TryGetValue(queue, out answer);

    private static byte[] Answer(string queue, IReadOnlyCollection<DaySchedule> days) =>
        JsonSerializer.SerializeToUtf8Bytes(
            new
            {
                queue,
                days = days.OrderBy(day => day.Day).Select(day => new
                {
                    day.Day,
                    day.Version,
                    IssuedAt = day.IssuedAt.InKyiv(),
                    Outages = day.Outages[queue].Select(outage => new { From = outage.From.InKyiv(), To = outage.To.InKyiv() }),
                }),
            },
            JsonSerializerOptions.Web);
}
