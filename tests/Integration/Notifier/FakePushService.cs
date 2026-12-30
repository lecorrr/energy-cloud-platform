using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace EnergyCloud.Integration.Notifier;

internal sealed record Message(string Token, string Text, long Version, long At);

/// <summary>Answers like Firebase Cloud Messaging, or as badly as a test wants it to.</summary>
internal sealed class FakePushService : IAsyncDisposable
{
    public const string Unregistered =
        """{"error":{"code":404,"status":"NOT_FOUND","details":[{"errorCode":"UNREGISTERED"}]}}""";

    private readonly WebApplication _app;
    private readonly ConcurrentQueue<Message> _accepted = [];
    private int _requests;

    public FakePushService()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        _app = builder.Build();
        _app.MapPost("/v1/projects/vohnyk/messages:send", Receive);
        // In these tests it is the one instance of the API too, which the notifier asks whether it is well.
        _app.MapGet("/health/ready", () => Results.Ok());
    }

    public string Url => _app.Urls.Single();

    /// <summary>The messages that were accepted, in their order.</summary>
    public IReadOnlyList<Message> Accepted => [.. _accepted];

    public int Requests => _requests;

    /// <summary>What to answer instead of 200: gets the number of the request and the phone's token.</summary>
    public Func<int, string, IResult?> Answer { get; set; } = (_, _) => null;

    /// <summary>What happens after a message was accepted and before the notifier hears of it.</summary>
    public Func<int, Task> AfterAccepting { get; set; } = _ => Task.CompletedTask;

    public Task Start() => _app.StartAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private async Task<IResult> Receive(JsonElement body)
    {
        var request = Interlocked.Increment(ref _requests);
        var message = body.GetProperty("message");
        var token = message.GetProperty("token").GetString()!;
        if (Answer(request, token) is { } answer)
        {
            return answer;
        }
        _accepted.Enqueue(new(
            token,
            message.GetProperty("notification").GetProperty("body").GetString()!,
            long.Parse(message.GetProperty("data").GetProperty("version").GetString()!, null),
            Environment.TickCount64));
        await AfterAccepting(request);
        return Results.Ok(new { name = $"projects/vohnyk/messages/{request}" });
    }
}
