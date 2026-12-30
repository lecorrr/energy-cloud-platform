using EnergyCloud.Common;
using EnergyCloud.Notifier.Campaigns;
using Microsoft.Extensions.Options;

namespace EnergyCloud.Notifier.Pacing;

/// <summary>
/// A push to everybody is the largest load that this platform gets, and we cause it ourselves. So the number of phones
/// decides how many instances of the API there should be, and the number of instances that really answer decides how
/// fast the phones are told. If the instances come late or not at all, the campaign takes longer and nothing breaks.
/// </summary>
internal sealed class Pace(IOptions<PaceOptions> options, ApiInstances instances, ILogger<Pace> logger)
{
    private double PhonesPerSecondPerPod =>
        options.Value.RequestsPerSecondPerPod * options.Value.Share / options.Value.RequestsPerPhone;

    public int PodsFor(int phones) =>
        (int)Math.Ceiling(phones / options.Value.Deadline.TotalSeconds / PhonesPerSecondPerPod);

    public async Task<double> PhonesPerSecond(CancellationToken cancel)
    {
        var answering = await instances.CountAnswering(cancel);
        if (answering == 0)
        {
            logger.LogWarning("Nobody is told anything while no instance of the API answers");
        }
        return answering * PhonesPerSecondPerPod;
    }
}

internal static class PacingExtensions
{
    public static void AddPacing(this IHostApplicationBuilder builder)
    {
        builder.AddCheckedOptions<PaceOptions>(PaceOptions.Section);
        builder.Services.AddSingleton<ApiInstances>();
        builder.Services.AddSingleton<Pace>();
    }

    /// <summary>How many instances of the API the campaign needs. The autoscaler asks this every few seconds.</summary>
    public static void MapCapacity(this IEndpointRouteBuilder routes) => routes.MapGet("/capacity",
        async (CampaignStore store, Pace pace, CancellationToken cancel) =>
            new { Pods = pace.PodsFor(await store.PhonesToTell(cancel)) });
}
