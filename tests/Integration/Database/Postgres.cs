using DbUp.Engine.Output;
using EnergyCloud.Common;
using EnergyCloud.Integration.Database;
using EnergyCloud.Schema;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(Postgres))]

namespace EnergyCloud.Integration.Database;

/// <summary>One server for all tests. Each test gets a database of its own, copied from one with the schema.</summary>
public sealed class Postgres : IAsyncLifetime
{
    private const string Password = "test";
    private const string Migrated = "migrated";

    // The second copy is always missing here. Only a database that is told to wait for it will notice.
    private readonly PostgreSqlContainer _server = new PostgreSqlBuilder("postgres:18.7-alpine")
        .WithPassword(Password)
        .WithCommand(
            "-c", "max_connections=400", "-c", "fsync=off",
            "-c", "synchronous_standby_names=missing", "-c", "synchronous_commit=local")
        .Build();

    private int _databases;

    public async ValueTask InitializeAsync()
    {
        await _server.StartAsync();
        await Administer(
            $"create role energy login password '{Password}'",
            $"create role api login password '{Password}'",
            $"create role notifier login password '{Password}'",
            $"create database {Migrated} owner energy",
            // As the operator in the cluster does it: nobody gets in who was not given the right.
            $"revoke connect on database {Migrated} from public");
        await Migrations.Run(Options(Migrated, "energy"), new NoOpUpgradeLog());
    }

    public ValueTask DisposeAsync() => _server.DisposeAsync();

    /// <summary>The name of a new database with the schema and without rows.</summary>
    public async Task<string> NewDatabase()
    {
        var name = $"test_{Interlocked.Increment(ref _databases)}";
        await Administer($"create database {name} template {Migrated} owner energy");
        return name;
    }

    public DatabaseOptions Options(string database, string user, int timeoutSeconds = 10) => new()
    {
        Host = _server.Hostname,
        Port = _server.GetMappedPublicPort(PostgreSqlBuilder.PostgreSqlPort),
        Name = database,
        User = user,
        Password = Password,
        TimeoutSeconds = timeoutSeconds,
    };

    public async Task Administer(params string[] statements)
    {
        await using var connection = new NpgsqlConnection(Options("postgres", "postgres").Connection("tests").ConnectionString);
        await connection.OpenAsync();
        foreach (var statement in statements)
        {
            await using var command = new NpgsqlCommand(statement, connection);
            await command.ExecuteNonQueryAsync();
        }
    }
}
