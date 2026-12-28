using ClippyJobs.Core.Application;
using ClippyJobs.Core.Infrastructure;
using ClippyJobs.DbMigrator;
using ClippyJobs.DbMigrator.DemoUsers;
using ClippyJobs.Common;
using ClippyJobs.SyntheticData;
using ClippyJobs.SyntheticData.Seeding;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);
builder.AddClippyJobsSerilog();

var connectionString = builder.Configuration.GetConnectionString("ClippyJobs");
builder.Services.AddDemoUsers(connectionString);

var seedSyntheticData = builder.Configuration.GetValue<bool>("SEED_SYNTHETIC_DATA");
if (seedSyntheticData)
{
    builder.Services.AddClippyJobsHosting();
    builder.Services.AddClippyJobsApplication();
    builder.Services.AddClippyJobsInfrastructure(builder.Configuration);
    builder.Services.AddSyntheticData();
}

using var host = builder.Build();
var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("DbMigrator");

var apiDbPassword = builder.Configuration["API_DB_PASSWORD"];
var idpDbPassword = builder.Configuration["IDP_DB_PASSWORD"];
if (string.IsNullOrWhiteSpace(connectionString) || string.IsNullOrWhiteSpace(apiDbPassword) || string.IsNullOrWhiteSpace(idpDbPassword))
{
    logger.LogError("ConnectionStrings__ClippyJobs, API_DB_PASSWORD and IDP_DB_PASSWORD must be set");
    return 1;
}

var result = DatabaseMigrator.Migrate(connectionString, new DatabaseLoginPasswords { Api = apiDbPassword, Idp = idpDbPassword }, new LoggerUpgradeLog(logger));
if (!result.Successful)
{
    logger.LogError(result.Error, "Migration failed in script {Script}", result.ErrorScript?.Name);
    return 1;
}

logger.LogInformation("Database is up to date ({Count} scripts executed)", result.Scripts.Count());

try
{
    await using var scope = host.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<DemoUserSeeder>().SeedAsync();
}
catch (Exception exception)
{
    logger.LogError(exception, "Creating the demo users failed");
    return 1;
}

if (seedSyntheticData)
{
    try
    {
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SyntheticDataSeeder>().SeedAsync(CancellationToken.None);
        logger.LogInformation("Synthetic data is seeded");
    }
    catch (Exception exception)
    {
        logger.LogError(exception, "Seeding the synthetic data failed");
        return 1;
    }
}

return 0;
