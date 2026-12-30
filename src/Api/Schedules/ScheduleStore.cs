using Npgsql;

namespace EnergyCloud.Api.Schedules;

internal interface IScheduleStore
{
    Task<StoredSchedule> Add(string messageId, ScheduleMessage message, CancellationToken cancel);
}

/// <param name="IsNew">False if the same message had already been stored.</param>
/// <param name="IsCurrent">False if a schedule for that day was issued later than this one.</param>
internal sealed record StoredSchedule(long Version, bool IsNew, bool IsCurrent);

internal sealed class ScheduleStore(NpgsqlDataSource database) : IScheduleStore
{
    private const long WritingSchedules = 1;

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
