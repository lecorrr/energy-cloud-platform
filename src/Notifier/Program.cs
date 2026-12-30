using EnergyCloud.Common;
using EnergyCloud.Notifier.Campaigns;
using EnergyCloud.Notifier.Pacing;
using EnergyCloud.Notifier.Push;

var builder = WebApplication.CreateSlimBuilder(args);
builder.AddCommon("notifier");
builder.AddPacing();
builder.AddPushService();
builder.Services.AddSingleton<CampaignStore>();
builder.Services.AddHostedService<CampaignRunner>();

var app = builder.Build();
app.MapHealth();
app.MapCapacity();
await app.RunAsync();
