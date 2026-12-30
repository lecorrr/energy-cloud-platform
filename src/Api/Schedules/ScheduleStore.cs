using EnergyCloud.Common;
using Npgsql;

namespace EnergyCloud.Api.Schedules;

internal interface IScheduleStore
{
    Task<ScheduleBoard> ReadCurrent(DateOnly from);

    Task<StoredSchedule> Add(string messageId, ScheduleMessage message, CancellationToken cancel);
}

/// <param name="IsNew">False if the same message had already been stored.</param>
/// <param name="IsCurrent">False if a schedule for that day was issued later than this one.</param>
internal sealed record StoredSchedule(long Version, bool IsNew, bool IsCurrent);

internal sealed class ScheduleStore(NpgsqlDataSource database) : IScheduleStore
{
    private const long WritingSchedules = 1;

    public async Task<ScheduleBoard> ReadCurrent(DateOnly from)
    {
        // One statement, so the newest version and the schedules are from the same moment.
        await using var command = database.CreateCommand(
            """
            select newest.version, s.version, s.day, s.issued_at, o.queue, lower(o.period), upper(o.period)
            from (select coalesce(max(version), 0) as version from schedules) newest
            left join current_schedules s on s.day >= $1
            left join outages o on o.version = s.version
            order by s.day, o.queue, o.period
            """);
        command.Parameters.Add(new() { Value = from });

        var newest = 0L;
        var rows = new List<(long Version, DateOnly Day, DateTimeOffset IssuedAt, string? Queue, Outage Outage)>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            newest = reader.GetInt64(0);
            if (await reader.IsDBNullAsync(1))
            {
                break;
            }
            var hasOutage = !await reader.IsDBNullAsync(4);
            rows.Add((
                reader.GetInt64(1),
                reader.GetFieldValue<DateOnly>(2),
                reader.GetFieldValue<DateTimeOffset>(3),
                hasOutage ? reader.GetString(4) : null,
                hasOutage ? new(reader.GetFieldValue<DateTimeOffset>(5), reader.GetFieldValue<DateTimeOffset>(6)) : default));
        }
        return new ScheduleBoard(newest, [.. rows
            .GroupBy(row => (row.Day, row.Version, row.IssuedAt))
            .Select(day => new DaySchedule(day.Key.Day, day.Key.Version, day.Key.IssuedAt,
                day.Where(row => row.Queue is not null).ToLookup(row => row.Queue!, row => row.Outage)))]);
    }

    public async Task<StoredSchedule> Add(string messageId, ScheduleMessage message, CancellationToken cancel)
    {
        await using var connection = await database.OpenConnectionAsync(cancel);
        await using var transaction = await connection.BeginTransactionAsync(cancel);

        // One at a time, so that versions become visible in their order. Otherwise an instance could see version 8, call
        // itself up to date, and miss a 7 that is still being written.
        await Execute(connection, "select pg_advisory_xact_lock($1)", [new() { Value = WritingSchedules }], cancel);
        var added = await Execute(
            connection,
            """
            insert into schedules (message_id, day, issued_at) values ($1, $2, $3)
            on conflict (message_id) do nothing
            returning version
            """,
            [new() { Value = messageId }, new() { Value = message.Day }, new() { Value = message.IssuedAt.ToUniversalTime() }],
            cancel);
        if (added is long version)
        {
            var outages = message.Outages.ToList();
            await Execute(
                connection,
                """
                insert into outages (version, queue, period)
                select $1, queue, tstzrange(starts_at, ends_at)
                from unnest($2::text[], $3::timestamptz[], $4::timestamptz[]) o (queue, starts_at, ends_at)
                """,
                [
                    new() { Value = version },
                    new() { Value = outages.ConvertAll(outage => outage.Queue) },
                    new() { Value = outages.ConvertAll(outage => outage.Outage.From.UtcDateTime) },
                    new() { Value = outages.ConvertAll(outage => outage.Outage.To.UtcDateTime) },
                ],
                cancel);
        }
        await transaction.CommitAsync(cancel);
        return await Find(connection, messageId, isNew: added is not null, cancel);
    }

    private static async Task<StoredSchedule> Find(
        NpgsqlConnection connection, string messageId, bool isNew, CancellationToken cancel)
    {
        await using var command = new NpgsqlCommand(
            """
            select version, exists (select from current_schedules c where c.version = s.version)
            from schedules s
            where message_id = $1
            """,
            connection);
        command.Parameters.Add(new() { Value = messageId });
        await using var reader = await command.ExecuteReaderAsync(cancel);
        await reader.ReadAsync(cancel);
        return new StoredSchedule(reader.GetInt64(0), isNew, reader.GetBoolean(1));
    }

    private static async Task<object?> Execute(
        NpgsqlConnection connection, string sql, NpgsqlParameter[] parameters, CancellationToken cancel)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddRange(parameters);
        return await command.ExecuteScalarAsync(cancel);
    }
}
