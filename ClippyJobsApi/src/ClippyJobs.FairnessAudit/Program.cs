using System.Runtime.InteropServices;
using ClippyJobs.Core.Application;
using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Infrastructure;
using ClippyJobs.FairnessAudit;
using ClippyJobs.Hosting;
using ClippyJobs.SyntheticData;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var request = AuditRequest.Parse(args, out var argumentError);
if (request is null)
{
    await Console.Error.WriteLineAsync($"{argumentError}{Environment.NewLine}{AuditRequest.Usage}");
    return 1;
}

var builder = Host.CreateApplicationBuilder(args);
builder.AddClippyJobsSerilog();
builder.Services.AddClippyJobsFairnessAudit(builder.Configuration);

using var host = builder.Build();
var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("FairnessAudit");

if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("ClippyJobs")))
{
    logger.LogError("ConnectionStrings__ClippyJobs must be set");
    return 1;
}

using var cancellation = new CancellationTokenSource();
using var termination = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
{
    context.Cancel = true;
    cancellation.Cancel();
});
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

try
{
    var outcome = await host.Services.GetRequiredService<FairnessAuditRunner>().RunAsync(request, cancellation.Token);
    logger.LogInformation("Audit {AuditId}: {Status}{Alarm}", outcome.AuditId, outcome.Status, outcome.HasAlarm ? ", ALARM" : string.Empty);
    if (outcome.Error is not null)
    {
        logger.LogError("The audit failed: {Error}", outcome.Error);
    }

    return outcome.Status is FairnessAuditStatus.Completed or FairnessAuditStatus.Incomplete ? 0 : 1;
}
catch (Exception exception)
{
    logger.LogError(exception, "The audit could not be started");
    return 1;
}

namespace ClippyJobs.FairnessAudit
{
    public static class FairnessAuditServices
    {
        /// <summary>Registers the audit and everything it uses from Core. Public so tests can compose the same graph with a fake agent.</summary>
        public static IServiceCollection AddClippyJobsFairnessAudit(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddClippyJobsHosting();
            services.AddClippyJobsApplication();
            services.AddClippyJobsInfrastructure(configuration);
            services.AddSingleton(TimeProvider.System);
            services.Configure<ScreeningOptions>(configuration.GetSection("Screening"));
            services.Configure<FairnessAuditOptions>(configuration.GetSection("FairnessAudit"));
            services.AddScoped<AuditPairBuilder>();
            services.AddTransient<FairnessAuditRunner>();
            services.AddTransient<AssessmentCollector>();
            return services;
        }
    }
}
