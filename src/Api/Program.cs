using EnergyCloud.Api;
using EnergyCloud.Api.Accounts;
using EnergyCloud.Api.Readings;
using EnergyCloud.Api.Schedules;
using EnergyCloud.Api.Security;
using EnergyCloud.Common;

var builder = WebApplication.CreateSlimBuilder(args);
builder.AddCommon("api");
builder.AddLoadShedding();
builder.AddCustomerTokens();
builder.AddSchedules();
builder.AddAccounts();
builder.AddReadings();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DatabaseAway>();

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapHealth();
app.MapSchedules();
app.MapAccounts();
app.MapReadings();
await app.RunAsync();
