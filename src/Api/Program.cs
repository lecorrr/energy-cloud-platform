using EnergyCloud.Common;

var builder = WebApplication.CreateSlimBuilder(args);
builder.AddCommon("api");

var app = builder.Build();
app.MapHealth();
await app.RunAsync();
