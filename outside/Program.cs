using EnergyCloud.Common;
using EnergyCloud.Outside;

// Everything that is not ours and cannot come along: the grid operator, the push service and the phones.
var builder = WebApplication.CreateSlimBuilder(args);
builder.Configuration.AddKeyPerFile("/run/secrets", optional: true);
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
builder.AddCheckedOptions<OutsideOptions>(OutsideOptions.Section);
builder.Services.AddSingleton<Platform>();
builder.Services.AddSingleton<Report>();
builder.Services.AddSingleton<GridOperator>();
builder.Services.AddSingleton<Phones>();
builder.Services.AddSingleton<Meters>();
builder.Services.AddHostedService(services => services.GetRequiredService<Meters>());

var app = builder.Build();
app.MapGet("/health", () => Results.Ok());
// The address and the message of Firebase Cloud Messaging, HTTP v1.
app.MapPost("/v1/projects/vohnyk/messages:send", (PushRequest request, Phones phones) => phones.Receive(request.Message));
app.MapPost("/visits", (VisitOrder order, Phones phones) => phones.Visit(order));
app.MapPost("/schedules", (ScheduleOrder order, GridOperator grid, CancellationToken cancel) => grid.Announce(order, cancel));
app.MapPost("/readings", (ReadingOrder order, Meters meters) => meters.Order(order));
app.MapGet("/readings", (Meters meters) => meters.Confirmed);
app.MapGet("/report", (Report report) => report.Show());
await app.RunAsync();
