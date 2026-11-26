using Microsoft.Extensions.Hosting;
using Serilog;

namespace ClippyJobs.Hosting;

public static class SerilogExtensions
{
    public static TBuilder AddClippyJobsSerilog<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        // Forbidden in logs: CV content, prompts, model responses, tokens, passwords, hashes (arc42 8.6)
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
