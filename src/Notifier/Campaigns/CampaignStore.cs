using EnergyCloud.Common;
using Npgsql;

namespace EnergyCloud.Notifier.Campaigns;

internal sealed class CampaignStore(NpgsqlDataSource database)
{
    private const long SendingCampaigns = 2;

    /// <summary>
    /// The turn to send, or null while another instance has it. It ends with the connection, so an instance that is
    /// gone does not keep it, and one that has lost it cannot write down any progress.
    /// </summary>
    public async Task<CampaignTurn?> TryTakeTurn(CancellationToken cancel)
    {
        var connection = await database.OpenConnectionAsync(cancel);
        await using var command = new NpgsqlCommand("select pg_try_advisory_lock($1)", connection);
        command.Parameters.Add(new() { Value = SendingCampaigns });
        if (await command.ExecuteScalarAsync(cancel) is true)
        {
            return new CampaignTurn(connection);
        }
        await connection.DisposeAsync();
        return null;
    }

    public async Task<int> PhonesToTell(CancellationToken cancel)
    {
        await using var command = database.CreateCommand(
            "select coalesce(max(phones), 0) from campaigns where state = 'sending'");
        return await command.ExecuteScalarAsync(cancel) is int phones ? phones : 0;
    }
}

/// <summary>What only the instance may do that has the turn.</summary>
internal sealed class CampaignTurn(NpgsqlConnection connection) : IAsyncDisposable
{
    /// <summary>The campaign to go on with: the one for the nearest day.</summary>
    public async Task<Campaign?> Next(DateOnly today, CancellationToken cancel)
    {
        await Execute(
            """
            update campaigns c set state = 'superseded', finished_at = now()
            where state = 'sending'
              and not exists (select from current_schedules s where s.version = c.version and s.day >= $1)
            """,
            [today], cancel);
        await Start(today, cancel);
        return await Find(cancel);
    }

    public async Task<IReadOnlyList<Phone>> PhonesAfter(Campaign campaign, int count, CancellationToken cancel)
    {
        await using var command = Command(
            """
            select p.id, p.token, c.queue
            from phones p join customers c on c.id = p.customer_id
            where p.id > $1 and c.queue = any (select unnest(queues) from campaigns where version = $2)
            order by p.id
            limit $3
            """,
            [campaign.LastPhone, campaign.Version, count]);
        await using var reader = await command.ExecuteReaderAsync(cancel);
        var phones = new List<Phone>(count);
        while (await reader.ReadAsync(cancel))
        {
            phones.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetString(2)));
        }
        return phones;
    }

    /// <summary>Everybody up to this phone was told. If this is lost, the same phones are told again, not left out.</summary>
    public async Task Advance(Campaign campaign, long lastPhone, int told, IReadOnlyList<long> gone, CancellationToken cancel)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancel);
        await Execute(
            "update campaigns set last_phone = $2, told = told + $3 where version = $1",
            [campaign.Version, lastPhone, told], cancel);
        await Execute("delete from phones where id = any ($1)", [gone], cancel);
        await transaction.CommitAsync(cancel);
    }

    /// <summary>Says how many phones took the message, and how long it all took.</summary>
    public async Task<(int Told, TimeSpan Took)> Finish(Campaign campaign, CancellationToken cancel)
    {
        await using var command = Command(
            "update campaigns set state = 'done', finished_at = now() where version = $1 returning told, now() - started_at",
            [campaign.Version]);
        await using var reader = await command.ExecuteReaderAsync(cancel);
        await reader.ReadAsync(cancel);
        return (reader.GetInt32(0), reader.GetFieldValue<TimeSpan>(1));
    }

    public ValueTask DisposeAsync() => connection.DisposeAsync();

    /// <summary>
    /// Begins a campaign for each schedule that counts and has none, for the queues where something changed. What a
    /// customer was told last is either the newest schedule that reached everybody or one that was begun after it, so
    /// a queue is told again if the new schedule differs from any of these. The first one of a day is for everybody.
    /// </summary>
    private async Task Start(DateOnly today, CancellationToken cancel) => await Execute(
        """
        with fresh as (
            select version, day from current_schedules s
            where day >= $1 and not exists (select from campaigns c where c.version = s.version)
        ), announced as (
            select day, version, state from campaigns join schedules using (version) where day >= $1
        ), last_done as (
            select day, max(version) as version from announced where state = 'done' group by day
        ), changed as (
            select f.version, coalesce(array_agg(q.queue) filter (where d.version is null or exists (
                select from announced a
                where a.day = f.day and a.version >= d.version
                  and (select range_agg(period) from outages o where o.version = a.version and o.queue = q.queue)
                      is distinct from
                      (select range_agg(period) from outages o where o.version = f.version and o.queue = q.queue)
            )), '{}') as queues
            from fresh f left join last_done d using (day) cross join unnest($2::text[]) q (queue)
            group by f.version
        )
        insert into campaigns (version, queues, phones, state, finished_at)
        select version, queues,
               (select count(*) from phones p join customers c on c.id = p.customer_id where c.queue = any (queues)),
               case when queues = '{}' then 'done' else 'sending' end,
               case when queues = '{}' then now() end
        from changed
        """,
        [today, OutageQueues.All.ToArray()], cancel);

    private async Task<Campaign?> Find(CancellationToken cancel)
    {
        await using var command = Command(
            """
            select c.version, s.day, c.phones, c.last_phone, o.queue, lower(o.period), upper(o.period)
            from (
                select * from campaigns join schedules using (version) where state = 'sending' order by day limit 1
            ) c
            join schedules s using (version)
            left join outages o using (version)
            order by o.queue, o.period
            """,
            []);
        await using var reader = await command.ExecuteReaderAsync(cancel);
        var outages = new List<(string Queue, Outage Outage)>();
        (long Version, DateOnly Day, int Phones, long LastPhone)? found = null;
        while (await reader.ReadAsync(cancel))
        {
            found = (reader.GetInt64(0), reader.GetFieldValue<DateOnly>(1), reader.GetInt32(2), reader.GetInt64(3));
            if (!await reader.IsDBNullAsync(4, cancel))
            {
                outages.Add((reader.GetString(4), new(
                    reader.GetFieldValue<DateTimeOffset>(5), reader.GetFieldValue<DateTimeOffset>(6))));
            }
        }
        return found is { } campaign
            ? new Campaign(
                campaign.Version, campaign.Day, campaign.Phones, campaign.LastPhone,
                outages.ToLookup(outage => outage.Queue, outage => outage.Outage))
            : null;
    }

    private async Task Execute(string sql, object[] values, CancellationToken cancel)
    {
        await using var command = Command(sql, values);
        await command.ExecuteNonQueryAsync(cancel);
    }

    private NpgsqlCommand Command(string sql, object[] values)
    {
        var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddRange(Array.ConvertAll(values, value => new NpgsqlParameter { Value = value }));
        return command;
    }
}
