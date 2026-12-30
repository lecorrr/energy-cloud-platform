using EnergyCloud.Common;
using Npgsql;

namespace EnergyCloud.Integration.Database;

/// <summary>What the database refuses by itself, whatever the services do.</summary>
public sealed class RuleTests(Postgres server) : IAsyncLifetime
{
    private const string Customer = "00000000-0000-0000-0000-000000000001";

    private static readonly Dictionary<string, string> _violations = new()
    {
        ["outage_queue_is_one_of_twelve"] = $"insert into customers values ('{Customer}', '7.1', 0)",
        ["phones_belong_to_a_customer"] = $"insert into phones (customer_id, token) values ('{Customer}', 'a')",
        ["phones_one_per_token"] =
            $"""
            insert into customers values ('{Customer}', '1.1', 0);
            insert into phones (customer_id, token) values ('{Customer}', 'a'), ('{Customer}', 'a')
            """,
        ["schedules_one_per_message"] =
            "insert into schedules (message_id, day, issued_at) values ('a', '2026-12-30', now()), ('a', '2026-12-30', now())",
        ["outages_belong_to_a_schedule"] = "insert into outages values (1, '1.1', '[2026-12-30 08:00, 2026-12-30 12:00)')",
        ["outages_have_a_start_and_an_end"] =
            """
            insert into schedules (message_id, day, issued_at) values ('a', '2026-12-30', now());
            insert into outages values (1, '1.1', '[2026-12-30 08:00,)')
            """,
        ["outages_do_not_overlap"] =
            """
            insert into schedules (message_id, day, issued_at) values ('a', '2026-12-30', now());
            insert into outages values
                (1, '1.1', '[2026-12-30 08:00, 2026-12-30 12:00)'), (1, '1.1', '[2026-12-30 11:00, 2026-12-30 14:00)')
            """,
        ["readings_belong_to_a_customer"] = $"insert into readings values ('{Customer}', gen_random_uuid(), 1, now())",
        ["readings_fit_on_a_meter"] =
            $"""
            insert into customers values ('{Customer}', '1.1', 0);
            insert into readings values ('{Customer}', gen_random_uuid(), 10000000, now())
            """,
        ["readings_one_per_id"] =
            $"""
            insert into customers values ('{Customer}', '1.1', 0);
            insert into readings values ('{Customer}', '{Customer}', 1, now()), ('{Customer}', '{Customer}', 2, now())
            """,
        ["campaigns_announce_a_schedule"] = "insert into campaigns (version, queues, phones) values (1, '{}', 0)",
        ["campaigns_count_phones"] = Campaign("phones", "-1"),
        ["campaigns_state"] = Campaign("phones, state, finished_at", "0, 'paused', now()"),
        ["campaigns_count_told"] = Campaign("phones, told", "0, -1"),
        ["campaigns_end_when_finished"] = Campaign("phones, state", "0, 'done'"),
    };

    private TestDatabase? _database;

    public static TheoryData<string> Rules => [.. _violations.Keys];

    private TestDatabase Database => _database!;

    public async ValueTask InitializeAsync() => _database = await TestDatabase.Create(server);

    public ValueTask DisposeAsync() => Database.DisposeAsync();

    [Theory]
    [MemberData(nameof(Rules))]
    public async Task A_rule_holds(string rule)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() => Database.Run(_violations[rule]));

        Assert.Equal(rule, error.ConstraintName);
    }

    [Fact]
    public async Task Every_rule_has_its_violation_above()
    {
        var rules = await Database.List<string>(
            """
            select conname::text from pg_constraint k
            where connamespace = 'public'::regnamespace and contype <> 'n'
              and conrelid <> coalesce(to_regclass('schemaversions'), 0)
              -- The key of a table that counts its rows itself cannot be violated by a mistake.
              and not (contype = 'p' and array_length(conkey, 1) = 1)
            order by 1
            """);

        Assert.Equal(_violations.Keys.Order(StringComparer.Ordinal), rules.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Tables_follow_the_house_rules() => Assert.Empty(await Database.List<string>(
        """
        select conrelid::regclass || '.' || conname || ': foreign key without an index'
        from pg_constraint k
        where contype = 'f' and not exists (
            select from pg_index i where i.indrelid = k.conrelid and i.indpred is null and i.indkey[0] = any (k.conkey))
        union all
        select conrelid::regclass || '.' || conname || ': check without a name of its own'
        from pg_constraint
        where contype = 'c' and connamespace = 'public'::regnamespace and conname ~ '_check\d*$'
        union all
        select attrelid::regclass || '.' || attname || ': type ' || format_type(atttypid, atttypmod)
        from pg_attribute a join pg_class t on t.oid = a.attrelid
        where t.relkind = 'r' and t.relnamespace = 'public'::regnamespace and t.relname <> 'schemaversions'
          and attnum > 0 and not attisdropped
          and (atttypid in ('timestamp'::regtype, 'bpchar'::regtype, 'money'::regtype, 'real'::regtype)
               or (atttypid = 'numeric'::regtype and atttypmod = -1))
        """));

    [Fact]
    public async Task The_services_know_the_same_queues_as_the_database()
    {
        foreach (var queue in OutageQueues.All)
        {
            Assert.Equal(queue, await Database.One<string>($"select '{queue}'::outage_queue::text"));
        }
        Assert.Equal(12, OutageQueues.All.Distinct().Count());
    }

    [Theory]
    [InlineData("api", "update readings set kwh = 0")]
    [InlineData("api", "delete from readings")]
    [InlineData("api", "update schedules set day = '2026-12-30'")]
    [InlineData("api", "select token from phones")]
    [InlineData("api", "select state from campaigns")]
    [InlineData("api", "create table mine (id int)")]
    [InlineData("notifier", "select kwh from readings")]
    [InlineData("notifier", "select balance_kopiykas from customers")]
    [InlineData("notifier", "insert into schedules (message_id, day, issued_at) values ('a', '2026-12-30', now())")]
    [InlineData("notifier", "delete from campaigns")]
    [InlineData("notifier", "drop table campaigns")]
    public async Task A_service_cannot_do_what_its_work_does_not_need(string service, string statement)
    {
        await using var database = NpgsqlDataSource.Create(Database.Options(service).Connection("tests"));
        await using var command = database.CreateCommand(statement);

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    private static string Campaign(string columns, string values) =>
        $$"""
        insert into schedules (message_id, day, issued_at) values ('a', '2026-12-30', now());
        insert into campaigns (version, queues, {{columns}}) values (1, '{}', {{values}})
        """;

    [Theory]
    [InlineData("api")]
    [InlineData("notifier")]
    public async Task A_service_may_connect_although_nobody_may_by_default(string service) =>
        Assert.True(await Database.One<bool>("select has_database_privilege($1, 'migrated', 'connect')", service));
}
