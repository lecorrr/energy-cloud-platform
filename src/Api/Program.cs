using EnergyCloud.Api.Schedules;
using EnergyCloud.Common;

var builder = WebApplication.CreateSlimBuilder(args);
builder.AddCommon("api");
builder.AddSchedules();
builder.Services.AddProblemDetails();

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.MapHealth();
app.MapSchedules();
await app.RunAsync();
