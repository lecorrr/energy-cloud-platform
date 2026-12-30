using System.Security.Claims;
using EnergyCloud.Api.Security;

namespace EnergyCloud.Api.Readings;

internal static class ReadingEndpoints
{
    private const int LargestMeter = 9_999_999;
    private static readonly TimeSpan _clocksDiffer = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _oldest = TimeSpan.FromDays(60);

    public static void AddReadings(this IHostApplicationBuilder builder) => builder.Services.AddSingleton<ReadingStore>();

    public static void MapReadings(this IEndpointRouteBuilder routes) =>
        routes.MapPut("/v1/readings/{id:guid}", Confirm).NeedsDatabase();

    private static async Task<IResult> Confirm(
        Guid id, Content content, ClaimsPrincipal user, ReadingStore store, TimeProvider time, CancellationToken cancel)
    {
        var now = time.GetUtcNow();
        if (content.Kwh is < 0 or > LargestMeter)
        {
            return Refuse($"A meter shows 0 to {LargestMeter} kWh.");
        }
        if (content.TakenAt > now + _clocksDiffer || content.TakenAt < now - _oldest)
        {
            return Refuse($"A reading is from the last {_oldest.TotalDays} days.");
        }

        var reading = new Reading(id, content.Kwh, content.TakenAt.ToUniversalTime());
        return await store.Add(user.CustomerId(), reading, cancel) switch
        {
            ReadingOutcome.Added => Results.Created($"/v1/readings/{id}", null),
            ReadingOutcome.AlreadyThere => Results.Ok(),
            ReadingOutcome.IdUsedForAnother => Results.Problem(
                "This id belongs to a reading with other numbers.", statusCode: StatusCodes.Status409Conflict),
            ReadingOutcome.MeterRanBackwards => Refuse("The meter showed more before, or less later."),
            var outcome => throw new InvalidOperationException($"Unknown outcome {outcome}"),
        };
    }

    private static IResult Refuse(string reason) =>
        Results.Problem(reason, statusCode: StatusCodes.Status422UnprocessableEntity);

    internal sealed record Content
    {
        public required int Kwh { get; init; }

        public required DateTimeOffset TakenAt { get; init; }
    }
}
