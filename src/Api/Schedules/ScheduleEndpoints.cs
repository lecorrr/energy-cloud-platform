using System.ComponentModel.DataAnnotations;
using EnergyCloud.Api.Security;
using EnergyCloud.Common;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.Options;

namespace EnergyCloud.Api.Schedules;

internal sealed class GridOperatorOptions
{
    public const string Section = "GridOperator";

    /// <summary>What the grid operator signs its messages with: whsec_ and base64.</summary>
    [Required]
    public string Secret { get; init; } = "";
}

internal static class ScheduleEndpoints
{
    public static void AddSchedules(this IHostApplicationBuilder builder)
    {
        builder.AddCheckedOptions<GridOperatorOptions>(GridOperatorOptions.Section);
        builder.Services.AddSingleton(services => new WebhookSignature(
            WebhookSignature.ReadSecret(services.GetRequiredService<IOptions<GridOperatorOptions>>().Value.Secret),
            services.GetRequiredService<TimeProvider>()));
        builder.Services.AddSingleton<IScheduleStore, ScheduleStore>();
        builder.Services.AddSingleton<ScheduleKeeper>();
        builder.Services.AddHostedService(services => services.GetRequiredService<ScheduleKeeper>());
    }

    public static void MapSchedules(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/v1/outages/{queue}", Show).AllowAnonymous();
        // Open to customers without a token, but not to anybody: the grid operator signs what it sends.
        routes.MapPost("/v1/schedules", Receive).AllowAnonymous().WithMetadata(new MaxBody(64 * 1024));
    }

    private static async Task<IResult> Show(
        string queue, long? atLeast, ScheduleKeeper keeper, HttpContext context, CancellationToken cancel)
    {
        var board = await keeper.AtLeast(atLeast ?? 0, cancel);
        if (board.Version < atLeast)
        {
            return Results.Problem($"There is no schedule version {atLeast}.", statusCode: StatusCodes.Status404NotFound);
        }
        context.Response.Headers.CacheControl = "no-store";
        return board.TryAnswer(queue, out var answer) ? Results.Bytes(answer, "application/json") : Results.NotFound();
    }

    private static async Task<IResult> Receive(
        HttpRequest request, WebhookSignature signature, IScheduleStore store, TimeProvider time,
        ILoggerFactory loggers, CancellationToken cancel)
    {
        using var body = new MemoryStream();
        await request.Body.CopyToAsync(body, cancel);
        if (!signature.IsValid(request.Headers, body.ToArray()))
        {
            return Results.Unauthorized();
        }

        ScheduleMessage message;
        try
        {
            message = ScheduleMessage.Parse(body.ToArray(), time.GetUtcNow());
        }
        catch (InvalidScheduleException e)
        {
            return Results.Problem(e.Message, statusCode: StatusCodes.Status422UnprocessableEntity);
        }

        var stored = await store.Add(request.Headers["webhook-id"].ToString(), message, cancel);
        loggers.CreateLogger(typeof(ScheduleEndpoints)).LogInformation(
            "Schedule {Version} for {Day}: new {IsNew}, current {IsCurrent}",
            stored.Version, message.Day, stored.IsNew, stored.IsCurrent);
        return Results.Ok(new { stored.Version, stored.IsCurrent });
    }

    private sealed record MaxBody(long? MaxRequestBodySize) : IRequestSizeLimitMetadata;
}
