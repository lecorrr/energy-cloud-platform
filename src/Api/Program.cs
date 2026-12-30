using EnergyCloud.Api.Accounts;
using EnergyCloud.Api.Schedules;
using EnergyCloud.Api.Security;
using EnergyCloud.Common;

var builder = WebApplication.CreateSlimBuilder(args);
builder.AddCommon("api");
builder.AddCustomerTokens();
builder.AddSchedules();
builder.AddAccounts();
builder.Services.AddProblemDetails();

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.MapHealth();
app.MapSchedules();
app.MapAccounts();
await app.RunAsync();
