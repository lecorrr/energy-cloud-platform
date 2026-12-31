using System.Collections.Concurrent;
using System.Net;
using System.Threading.Channels;

namespace EnergyCloud.Outside;

/// <param name="Customers">How many customers of local/customers.sql there are.</param>
internal sealed record ReadingOrder(int Count, int PerSecond, int Customers);

internal sealed record ConfirmedReading(Guid CustomerId, Guid Id, int Kwh);

/// <summary>People who send meter readings, and try until somebody confirms them.</summary>
internal sealed class Meters(Platform platform, Report report) : BackgroundService
{
    // Longer than a change of the primary database takes.
    private const int Tries = 40;

    // Every meter was at zero then and has counted one kWh a minute since, so a later reading is never smaller.
    private static readonly DateTimeOffset _installed = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly Channel<ReadingOrder> _orders = Channel.CreateUnbounded<ReadingOrder>();
    private readonly ConcurrentBag<ConfirmedReading> _confirmed = [];

    public IReadOnlyCollection<ConfirmedReading> Confirmed => _confirmed;

    public IResult Order(ReadingOrder order) => _orders.Writer.TryWrite(order) ? Results.Accepted() : Results.Conflict();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var order in _orders.Reader.ReadAllAsync(stoppingToken))
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1.0 / order.PerSecond));
            for (var sent = 0; sent < order.Count && await timer.WaitForNextTickAsync(stoppingToken); sent++)
            {
                _ = Send(Platform.CustomerId(Random.Shared.Next(order.Customers)));
            }
        }
    }

    private async Task Send(Guid customer)
    {
        var takenAt = DateTimeOffset.UtcNow;
        var reading = new ConfirmedReading(customer, Guid.NewGuid(), (int)(takenAt - _installed).TotalMinutes);
        report.Count("readingsSent");
        var confirmed = await Put(reading, takenAt);
        report.Count(confirmed ? "readingsConfirmed" : "readingsFailed");
        if (!confirmed)
        {
            return;
        }
        _confirmed.Add(reading);
        // Now and then an answer gets lost on the way, and the app sends the same once more.
        if (Random.Shared.Next(10) == 0 && !await Put(reading, takenAt))
        {
            report.Count("readingsFailed");
        }
    }

    private async Task<bool> Put(ConfirmedReading reading, DateTimeOffset takenAt)
    {
        var login = platform.LogIn(reading.CustomerId);
        using var response = await platform.Ask(
            "reading",
            () => new HttpRequestMessage(HttpMethod.Put, $"/v1/readings/{reading.Id}")
            {
                Headers = { Authorization = login },
                Content = JsonContent.Create(new { reading.Kwh, takenAt }),
            },
            Tries);
        return response?.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK;
    }
}
