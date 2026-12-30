namespace EnergyCloud.Api;

internal static class TryAgain
{
    private const int Seconds = 2;

    public static async ValueTask Tell(HttpContext context)
    {
        context.Response.Headers.RetryAfter = $"{Seconds}";
        await Results.Problem("Try again in a moment.", statusCode: StatusCodes.Status503ServiceUnavailable)
            .ExecuteAsync(context);
    }
}
