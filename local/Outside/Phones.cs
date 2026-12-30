using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Headers;
using EnergyCloud.Common;
using Microsoft.Extensions.Options;

namespace EnergyCloud.Outside;

internal sealed record PushRequest(PushMessage Message);

internal sealed record PushMessage(string Token, PushData Data);

internal sealed record PushData(DateOnly Day, string Version, string Queue);

/// <param name="Customers">How many customers of local/customers.sql there are.</param>
internal sealed record VisitOrder(int PerSecond, int Seconds, int Customers);

/// <summary>The push service and the people behind it. Every single one opens the app, some at once and some later.</summary>
internal sealed class Phones(Platform platform, GridOperator grid, Report report, IOptions<OutsideOptions> options)
{
    private const string TokenPrefix = "phone-";

    private readonly ConcurrentDictionary<(string Token, string Version), bool> _shown = new();

    public IResult Receive(PushMessage message)
    {
        if (!message.Token.StartsWith(TokenPrefix, StringComparison.Ordinal))
        {
            return Results.BadRequest();
        }
        report.Count("told");
        if (_shown.TryAdd((message.Token, message.Data.Version), true))
        {
            _ = Task.Run(() => OpenApp(message));
        }
        else
        {
            // The phone already shows this message, so its owner sees no second one.
            report.Count("toldTwice");
        }
        return Results.Ok(new { name = $"projects/vohnyk/messages/{Guid.NewGuid()}" });
    }

    /// <summary>People who open the app because they want to know, not because we told them something.</summary>
    public IResult Visit(VisitOrder order)
    {
        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
            var (visits, due) = (0, 0.0);
            while (visits < order.PerSecond * order.Seconds && await timer.WaitForNextTickAsync())
            {
                for (due += order.PerSecond / 10.0; visits < due; visits++)
                {
                    _ = Visit(Random.Shared.Next(order.Customers));
                }
            }
        });
        return Results.Accepted();
    }

    private async Task OpenApp(PushMessage message)
    {
        // Most people look soon and a few much later, but nobody waits five times as long as the average.
        var patience = Math.Min(-Math.Log(1 - Random.Shared.NextDouble()), 5);
        await Task.Delay(TimeSpan.FromSeconds(patience * options.Value.SecondsUntilOpened));
        var number = int.Parse(message.Token.AsSpan(TokenPrefix.Length), CultureInfo.InvariantCulture);
        var login = platform.LogIn(Platform.CustomerId(number));
        var opened = TimeProvider.System.GetTimestamp();
        var outages = ShowOutages(message.Data, login);
        using var account = await platform.Ask("account", () => Platform.Get("/v1/account", login));
        var saw = await outages ?? (account is { IsSuccessStatusCode: true } ? "opened" : "failed");
        report.Waited(TimeProvider.System.GetElapsedTime(opened), saw);
    }

    private async Task Visit(int number)
    {
        // People do not come all together with the tick of the clock above.
        await Task.Delay(Random.Shared.Next(100));
        var login = platform.LogIn(Platform.CustomerId(number));
        var opened = TimeProvider.System.GetTimestamp();
        var outages = platform.ShowOutages(OutageQueues.All[number % OutageQueues.All.Length], login);
        using var account = await platform.Ask("account", () => Platform.Get("/v1/account", login));
        var saw = await outages is not null && account is { IsSuccessStatusCode: true };
        report.Waited(TimeProvider.System.GetElapsedTime(opened), saw ? "visited" : "visitFailed");
    }

    /// <summary>Null if the person sees what the grid operator announced, and nothing older than what the push said.</summary>
    private async Task<string?> ShowOutages(PushData told, AuthenticationHeaderValue login)
    {
        if (await platform.ShowOutages(told.Queue, login, told.Version) is not { } days)
        {
            return "failed";
        }
        var day = days.FirstOrDefault(day => day.Day == told.Day);
        if (day is null || day.Version < long.Parse(told.Version, CultureInfo.InvariantCulture))
        {
            return "sawOldSchedule";
        }
        return grid.IsWhatWeAnnounced(day.Version, told.Queue, day.Outages) ? null : "sawWrongSchedule";
    }
}
