using Microsoft.Extensions.Hosting;
using Serilog;

namespace ClippyJobs.Hosting;

public static class SerilogExtensions
{
    /// <summary>
    /// Configures Serilog from the <c>Serilog</c> configuration section (levels, console and daily rolling file sinks,
    /// see arc42 8.6) and adds the <c>Application</c>, <c>MachineName</c> and log-context (<c>CorrelationId</c>) enrichers.
    /// </summary>
    /// <remarks>
    /// Forbidden in logs: CV content, prompts, model responses, tokens, passwords and hashes
    /// (arc42 8.6, "Logging and Observability"). Log identifiers and codes, never content.
    /// </remarks>
    public static TBuilder AddClippyJobsSerilog<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        var applicationName = builder.Environment.ApplicationName;

        builder.Services.AddSerilog((services, logger) => logger
            .ReadFrom.Configuration(builder.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Application", applicationName)
            .Enrich.WithMachineName());

        return builder;
    }
}
