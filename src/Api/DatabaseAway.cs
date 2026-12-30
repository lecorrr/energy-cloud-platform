using Microsoft.AspNetCore.Diagnostics;
using Npgsql;

namespace EnergyCloud.Api;

/// <summary>
/// The database did not answer in time. What was asked of it may still have happened, so the caller is told to ask for
/// the same again, and every request that changes something can be sent twice.
/// </summary>
internal sealed class DatabaseAway(ILogger<DatabaseAway> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancel)
    {
        if (exception is not NpgsqlException { IsTransient: true })
        {
            return false;
        }
        logger.LogWarning("The database did not answer: {Problem}", exception.Message);
        await TryAgain.Tell(context);
        return true;
    }
}
