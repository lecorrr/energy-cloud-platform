using System.ComponentModel.DataAnnotations;
using System.Threading.RateLimiting;
using EnergyCloud.Common;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace EnergyCloud.Api;

internal sealed class LoadOptions
{
    public const string Section = "Load";

    [Range(1, 10_000)]
    public int RequestsAtOnce { get; init; } = 100;
}

/// <summary>
/// An instance works on so many requests at once and refuses the next at the door. Without a limit they all wait for
/// each other, each takes longer than anybody waits, and the work is done for nobody.
/// </summary>
internal static class LoadShedding
{
    private const string NeedsDatabasePolicy = "database";
    private const double DatabaseShare = 0.6;

    public static void AddLoadShedding(this IHostApplicationBuilder builder)
    {
        builder.AddCheckedOptions<LoadOptions>(LoadOptions.Section);
        builder.Services.AddRateLimiter(limiter => limiter.OnRejected = (rejected, _) => TryAgain.Tell(rejected.HttpContext));
        builder.Services.AddOptions<RateLimiterOptions>().Configure<IOptions<LoadOptions>>((limiter, load) =>
        {
            limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, bool>(context =>
                context.Request.Path.StartsWithSegments("/health")
                    ? RateLimitPartition.GetNoLimiter(false)
                    : RateLimitPartition.GetConcurrencyLimiter(true, _ => new ConcurrencyLimiterOptions
                    {
                        PermitLimit = load.Value.RequestsAtOnce,
                    }));
            limiter.AddConcurrencyLimiter(NeedsDatabasePolicy, database =>
                database.PermitLimit = Math.Max(1, (int)(load.Value.RequestsAtOnce * DatabaseShare)));
        });
    }

    /// <summary>
    /// For what cannot be answered without the database. When that is silent, all of these wait for it, and there has
    /// to be room for those that are answered from memory.
    /// </summary>
    public static void NeedsDatabase(this RouteHandlerBuilder route) => route.RequireRateLimiting(NeedsDatabasePolicy);
}
