using System.ComponentModel.DataAnnotations;
using System.Net;
using EnergyCloud.Common;
using EnergyCloud.Notifier.Campaigns;
using Microsoft.Extensions.Options;

namespace EnergyCloud.Notifier.Push;

internal sealed class PushOptions
{
    public const string Section = "Push";

    [Required, Url]
    public string Url { get; init; } = "";

    [Required]
    public string Project { get; init; } = "";
}

/// <param name="Accepted">How many phones will get the message.</param>
/// <param name="Gone">The phones that no longer have the app.</param>
internal sealed record Delivery(int Accepted, IReadOnlyList<long> Gone);

/// <summary>
/// Firebase Cloud Messaging, HTTP v1. Each phone gets its own request. One message to a topic would reach everybody
/// too, but then Firebase decides how fast.
/// </summary>
internal sealed class PushService(IOptions<PushOptions> options, TimeProvider time, ILogger<PushService> logger)
    : IDisposable
{
    private static readonly TimeSpan[] _pauses = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(9)];

    private readonly HttpClient _http = new(new SocketsHttpHandler
    {
        MaxConnectionsPerServer = 50,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    })
    {
        Timeout = TimeSpan.FromSeconds(10),
    };

    public void Dispose() => _http.Dispose();

    /// <summary>
    /// Sends the campaign's message to these phones. Null if the service still takes it for some of them only: then the
    /// same phones come again later, unless there is a newer schedule by then. A phone that gets it twice shows it once.
    /// </summary>
    public async Task<Delivery?> Send(Campaign campaign, IReadOnlyList<Phone> phones, CancellationToken cancel)
    {
        var (accepted, gone, refused) = (0, new List<long>(), 0);
        var waiting = phones;
        for (var attempt = 0; ; attempt++)
        {
            var answers = await Task.WhenAll(waiting.Select(phone => Send(campaign, phone, cancel)));
            accepted += answers.Count(answer => answer.Outcome == Outcome.Accepted);
            refused += answers.Count(answer => answer.Outcome == Outcome.Refused);
            gone.AddRange(answers.Where(answer => answer.Outcome == Outcome.Gone).Select(answer => answer.Phone.Id));
            var failed = answers.Where(answer => answer.Outcome == Outcome.NotNow).ToList();
            if (failed.Count == 0)
            {
                break;
            }
            logger.LogWarning(
                "The push service did not take {Count} of {Phones} messages: {Problem}",
                failed.Count, phones.Count, failed[0].Problem);
            if (attempt == _pauses.Length)
            {
                return null;
            }
            waiting = failed.ConvertAll(answer => answer.Phone);
            await Task.Delay(_pauses[attempt], time, cancel);
        }
        // One bad address is that phone's problem. If nobody's message is accepted, the message itself is wrong.
        return refused < phones.Count
            ? new Delivery(accepted, gone)
            : throw new InvalidOperationException($"The push service refused all {refused} messages of a batch");
    }

    private async Task<Answer> Send(Campaign campaign, Phone phone, CancellationToken cancel)
    {
        try
        {
            using var response = await _http.PostAsJsonAsync(
                $"{options.Value.Url}/v1/projects/{options.Value.Project}/messages:send", Message(campaign, phone), cancel);
            if (response.IsSuccessStatusCode)
            {
                return new(phone, Outcome.Accepted);
            }
            var problem = $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync(cancel)}";
            var outcome = response.StatusCode switch
            {
                // A wrong address or project is a 404 as well, and must not cost anybody the messages.
                HttpStatusCode.NotFound when problem.Contains("UNREGISTERED", StringComparison.Ordinal) => Outcome.Gone,
                HttpStatusCode.BadRequest => Outcome.Refused,
                _ => Outcome.NotNow,
            };
            return new(phone, outcome, problem);
        }
        catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !cancel.IsCancellationRequested))
        {
            return new(phone, Outcome.NotNow, e.Message);
        }
    }

    private static object Message(Campaign campaign, Phone phone)
    {
        var replaces = $"outages-{campaign.Day:yyyy-MM-dd}";
        return new
        {
            message = new Dictionary<string, object>
            {
                ["token"] = phone.Token,
                ["notification"] = new { title = "Vohnyk", body = campaign.Text(phone.Queue) },
                ["data"] = new { day = $"{campaign.Day:yyyy-MM-dd}", version = $"{campaign.Version}", queue = phone.Queue },
                ["android"] = new { collapse_key = replaces, notification = new { tag = replaces } },
                ["apns"] = new { headers = new Dictionary<string, string> { ["apns-collapse-id"] = replaces } },
            },
        };
    }

    private enum Outcome
    {
        Accepted,
        Gone,
        Refused,
        NotNow,
    }

    private sealed record Answer(Phone Phone, Outcome Outcome, string? Problem = null);
}

internal static class PushExtensions
{
    public static void AddPushService(this IHostApplicationBuilder builder)
    {
        builder.AddCheckedOptions<PushOptions>(PushOptions.Section);
        builder.Services.AddSingleton<PushService>();
    }
}
