using Npgsql;

namespace EnergyCloud.Api.Readings;

internal sealed record Reading(Guid Id, int Kwh, DateTimeOffset TakenAt);

internal enum ReadingOutcome
{
    Added,
    AlreadyThere,
    IdUsedForAnother,
    MeterRanBackwards,
}

internal sealed class ReadingStore(NpgsqlDataSource database)
{
    /// <summary>
    /// When this returns that a reading is there, it is on both copies of the database. That also holds for one that was
    /// there before: its first request may have ended without an answer because the second copy was missing, and a
    /// statement that only reads would not wait for it. The message to the log makes it a write, which does.
    /// </summary>
    public async Task<ReadingOutcome> Add(Guid customerId, Reading reading, CancellationToken cancel)
    {
        await using var batch = database.CreateBatch();
        // One reading of a customer at a time. Two at once would not see each other when they look at their neighbours.
        batch.BatchCommands.Add(new("select pg_advisory_xact_lock(hashtextextended($1::text, 0))")
        {
            Parameters = { new() { Value = customerId } },
        });
        batch.BatchCommands.Add(new(
            """
            with earlier as (
                select kwh from readings where customer_id = $1 and taken_at <= $4 order by taken_at desc limit 1
            ), later as (
                select kwh from readings where customer_id = $1 and taken_at > $4 order by taken_at limit 1
            ), added as (
                insert into readings (customer_id, id, kwh, taken_at)
                select $1, $2, $3, $4
                where not exists (select from earlier where kwh > $3) and not exists (select from later where kwh < $3)
                on conflict (customer_id, id) do nothing
                returning true
            ), there as (
                select kwh = $3 and taken_at = $4 as same, pg_logical_emit_message(true, 'reading', $2::text)
                from readings where customer_id = $1 and id = $2
            )
            select exists (select from added), (select same from there)
            """)
        {
            Parameters =
            {
                new() { Value = customerId },
                new() { Value = reading.Id },
                new() { Value = reading.Kwh },
                new() { Value = reading.TakenAt },
            },
        });

        await using var reader = await batch.ExecuteReaderAsync(cancel);
        await reader.NextResultAsync(cancel);
        await reader.ReadAsync(cancel);
        var outcome = (Added: reader.GetBoolean(0), Same: await reader.IsDBNullAsync(1, cancel) ? null : (bool?)reader.GetBoolean(1)) switch
        {
            (true, _) => ReadingOutcome.Added,
            (_, true) => ReadingOutcome.AlreadyThere,
            (_, false) => ReadingOutcome.IdUsedForAnother,
            (_, null) => ReadingOutcome.MeterRanBackwards,
        };
        // The transaction ends after the last result, and only its end says that all of it happened.
        await reader.NextResultAsync(cancel);
        return outcome;
    }
}
