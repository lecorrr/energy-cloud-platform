using EnergyCloud.Common;
using Npgsql;

namespace EnergyCloud.Integration.Database;

/// <summary>A database of one test, seen by its owner.</summary>
public sealed class TestDatabase : IAsyncDisposable
{
    private readonly Postgres _server;
    private readonly string _name;
    private readonly NpgsqlDataSource _owner;

    private TestDatabase(Postgres server, string name)
    {
        (_server, _name) = (server, name);
        _owner = NpgsqlDataSource.Create(Options("energy").Connection("tests"));
    }

    public static async Task<TestDatabase> Create(Postgres server) => new(server, await server.NewDatabase());

    public DatabaseOptions Options(string user, int timeoutSeconds = 10) => _server.Options(_name, user, timeoutSeconds);

    public Task WaitForSecondCopy(bool wait) =>
        _server.Administer($"alter database {_name} set synchronous_commit = {(wait ? "on" : "local")}");

    /// <summary>Ends all connections and allows no new ones, as if the server were gone.</summary>
    public Task TakeAway() => _server.Administer(
        $"alter database {_name} allow_connections false",
        $"select pg_terminate_backend(pid) from pg_stat_activity where datname = '{_name}'");

    public async Task<Guid> AddCustomer(string queue = "3.1", long balance = 0, int phones = 0)
    {
        var id = Guid.NewGuid();
        await Run("insert into customers (id, queue, balance_kopiykas) values ($1, $2, $3)", id, queue, balance);
        await Run(
            "insert into phones (customer_id, token) select $1, $1::text || '-' || n from generate_series(1, $2) n",
            id, phones);
        return id;
    }

    public async Task Run(string sql, params object[] values)
    {
        await using var command = Command(sql, values);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<List<T>> List<T>(string sql, params object[] values)
    {
        await using var command = Command(sql, values);
        await using var reader = await command.ExecuteReaderAsync();
        var found = new List<T>();
        while (await reader.ReadAsync())
        {
            found.Add(reader.GetFieldValue<T>(0));
        }
        return found;
    }

    public async Task<T> One<T>(string sql, params object[] values) => Assert.Single(await List<T>(sql, values));

    /// <summary>A connection of its own, for what has to stay open while something else happens.</summary>
    public async Task<NpgsqlConnection> Connect() => await _owner.OpenConnectionAsync();

    public ValueTask DisposeAsync() => _owner.DisposeAsync();

    private NpgsqlCommand Command(string sql, object[] values)
    {
        var command = _owner.CreateCommand(sql);
        foreach (var value in values)
        {
            command.Parameters.Add(new() { Value = value });
        }
        return command;
    }
}
