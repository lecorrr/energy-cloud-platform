using EnergyCloud.Integration.Database;

namespace EnergyCloud.Integration.Api;

/// <summary>A test with a database and an API of its own.</summary>
public abstract class ApiTests(Postgres server) : IAsyncLifetime
{
    private TestDatabase? _database;
    private ApiHost? _api;

    protected static CancellationToken Cancel => TestContext.Current.CancellationToken;

    protected TestDatabase Database => _database!;

    private protected ApiHost Api => _api!;

    public async ValueTask InitializeAsync()
    {
        _database = await TestDatabase.Create(server);
        _api = new ApiHost(_database.Options("api", timeoutSeconds: 1));
    }

    public async ValueTask DisposeAsync()
    {
        await Api.DisposeAsync();
        await Database.DisposeAsync();
        GC.SuppressFinalize(this);
    }
}
