using EnergyCloud.Common;
using EnergyCloud.Notifier.Pacing;
using EnergyCloud.Notifier.Push;
using Npgsql;

namespace EnergyCloud.Notifier.Campaigns;

/// <summary>Tells the phones about new schedules, no faster than the API can answer those who then open the app.</summary>
internal sealed class CampaignRunner(
    CampaignStore store, PushService push, Pace pace, Readiness readiness, TimeProvider time,
    ILogger<CampaignRunner> logger) : BackgroundService
{
    private const int LargestBatch = 500;
    private static readonly TimeSpan _idle = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        readiness.Set();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var turn = await store.TryTakeTurn(stoppingToken);
                if (turn is not null)
                {
                    logger.LogInformation("It is this instance's turn to send");
                    await SendAll(turn, stoppingToken);
                }
            }
            catch (NpgsqlException e) when (e.IsTransient)
            {
                // Everything that matters is in the database, so there is nothing to clean up before the next try.
                logger.LogWarning("The database did not answer: {Problem}", e.Message);
            }
            await Task.Delay(_idle, time, stoppingToken);
        }
    }

    private async Task SendAll(CampaignTurn turn, CancellationToken cancel)
    {
        while (true)
        {
            var started = time.GetTimestamp();
            // After each batch the question is asked anew: a newer schedule, or one for today, goes first.
            var campaign = await turn.Next(time.GetUtcNow().DayInKyiv(), cancel);
            var phonesPerSecond = campaign is null ? 0 : await pace.PhonesPerSecond(cancel);
            if (campaign is null || phonesPerSecond == 0)
            {
                await Task.Delay(_idle, time, cancel);
                continue;
            }

            var phones = await turn.PhonesAfter(campaign, Math.Clamp((int)phonesPerSecond, 1, LargestBatch), cancel);
            if (phones.Count == 0)
            {
                var (told, took) = await turn.Finish(campaign, cancel);
                logger.LogInformation(
                    "Schedule {Version}: {Told} of {Phones} phones were told in {Seconds} s",
                    campaign.Version, told, campaign.Phones, (int)took.TotalSeconds);
                continue;
            }
            if (await push.Send(campaign, phones, cancel) is { } delivery)
            {
                await turn.Advance(campaign, phones[^1].Id, delivery.Accepted, delivery.Gone, cancel);
            }
            var rest = TimeSpan.FromSeconds(phones.Count / phonesPerSecond) - time.GetElapsedTime(started);
            await Task.Delay(rest > TimeSpan.Zero ? rest : TimeSpan.Zero, time, cancel);
        }
    }
}
