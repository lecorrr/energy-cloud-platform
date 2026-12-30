using DbUp.Engine.Output;
using EnergyCloud.Common;
using EnergyCloud.Schema;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
var options = configuration.GetRequiredSection(DatabaseOptions.Section).Get<DatabaseOptions>();
await Migrations.Run(options!, new ConsoleUpgradeLog());
