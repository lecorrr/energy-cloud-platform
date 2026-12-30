using EnergyCloud.Common;
using EnergyCloud.Notifier.Pacing;

var builder = WebApplication.CreateSlimBuilder(args);
builder.AddCommon("notifier");
builder.AddPacing();

var app = builder.Build();
app.MapHealth();
await app.RunAsync();
