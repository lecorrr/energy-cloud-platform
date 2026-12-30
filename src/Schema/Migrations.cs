using DbUp;
using DbUp.Engine.Output;
using DbUp.Postgresql;
using EnergyCloud.Common;
using Npgsql;

namespace EnergyCloud.Schema;

public static class Migrations
{
    private static readonly TimeSpan _patience = TimeSpan.FromMinutes(2);

    public static async Task Run(DatabaseOptions options, IUpgradeLog log)
    {
        var connection = options.Connection("schema");
        // A migration that waits for a lock makes everybody queue behind it. It gives up instead and is run again.
        connection.Options = "-c lock_timeout=5s";
        connection.CommandTimeout = 600;
        await using var database = NpgsqlDataSource.Create(connection);

        await WaitForRoles(database);
        var result = DeployChanges.To
            .PostgresqlDatabase(new PostgresqlConnectionManager(database))
            .WithScriptsEmbeddedInAssembly(typeof(Migrations).Assembly)
            .WithTransactionPerScript()
            .WithVariablesDisabled()
            .LogTo(log)
            .Build()
            .PerformUpgrade();
        if (!result.Successful)
        {
            throw new InvalidOperationException($"{result.ErrorScript?.Name ?? "The journal"} failed", result.Error);
        }
    }

    /// <summary>A new database already answers while the roles that get rights in it are still being made.</summary>
    private static async Task WaitForRoles(NpgsqlDataSource database)
    {
        using var deadline = new CancellationTokenSource(_patience);
        while (true)
        {
            string problem;
            try
            {
                await using var command = database.CreateCommand(
                    "select count(*) from pg_roles where rolname in ('api', 'notifier')");
                if (await command.ExecuteScalarAsync(CancellationToken.None) is 2L)
                {
                    return;
                }
                problem = "the roles api and notifier do not exist";
            }
            catch (NpgsqlException e) when (e.IsTransient)
            {
                problem = e.Message;
            }
            if (deadline.IsCancellationRequested)
            {
                throw new TimeoutException($"Waited {_patience.TotalSeconds} seconds for the database: {problem}");
            }
            await Task.Delay(TimeSpan.FromSeconds(1), CancellationToken.None);
        }
    }
}
