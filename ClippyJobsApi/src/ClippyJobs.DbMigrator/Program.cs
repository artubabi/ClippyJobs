using ClippyJobs.DbMigrator;
using ClippyJobs.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);
builder.AddClippyJobsSerilog();

using var host = builder.Build();
var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("DbMigrator");

var connectionString = builder.Configuration.GetConnectionString("ClippyJobs");
var idpDbPassword = builder.Configuration["IDP_DB_PASSWORD"];
if (string.IsNullOrWhiteSpace(connectionString) || string.IsNullOrWhiteSpace(idpDbPassword))
{
    logger.LogError("ConnectionStrings__ClippyJobs and IDP_DB_PASSWORD must be set");
    return 1;
}

var result = DatabaseMigrator.Migrate(connectionString, idpDbPassword, new LoggerUpgradeLog(logger));
if (!result.Successful)
{
    logger.LogError(result.Error, "Migration failed in script {Script}", result.ErrorScript?.Name);
    return 1;
}

logger.LogInformation("Database is up to date ({Count} scripts executed)", result.Scripts.Count());
return 0;
