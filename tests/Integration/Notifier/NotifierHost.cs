using EnergyCloud.Common;
using EnergyCloud.Notifier.Campaigns;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EnergyCloud.Integration.Notifier;

internal sealed class NotifierHost : WebApplicationFactory<CampaignRunner>
{
    private readonly Dictionary<string, string> _settings;
    private readonly TestLog _log = new(TestContext.Current.TestOutputHelper!);
    private readonly FastTime _time;

    public NotifierHost(DatabaseOptions database, string pushUrl, string apiPods, int phonesPerSecond, int secondMs)
    {
        _time = new(secondMs);
        _settings = new()
        {
            ["Database:Host"] = database.Host,
            ["Database:Port"] = $"{database.Port}",
            ["Database:Name"] = database.Name,
            ["Database:User"] = database.User,
            ["Database:Password"] = database.Password,
            ["Pace:ApiPods"] = apiPods,
            ["Pace:RequestsPerSecondPerPod"] = $"{phonesPerSecond}",
            ["Pace:Share"] = "1",
            ["Pace:RequestsPerPhone"] = "1",
            ["Pace:Deadline"] = "00:00:10",
            ["Push:Url"] = pushUrl,
            ["Push:Project"] = "vohnyk",
            [WebHostDefaults.ServerUrlsKey] = "http://127.0.0.1:0",
        };
        UseKestrel();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Production);
        builder.ConfigureLogging(logging => logging.ClearProviders().AddProvider(_log));
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time));
        foreach (var (name, value) in _settings)
        {
            builder.UseSetting(name, value);
        }
    }
}
