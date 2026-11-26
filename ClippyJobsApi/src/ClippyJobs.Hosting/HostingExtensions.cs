using ClippyJobs.Hosting.Correlation;
using ClippyJobs.Hosting.ErrorHandling;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace ClippyJobs.Hosting;

public static class HostingExtensions
{
    public static IServiceCollection AddClippyJobsHosting(
        this IServiceCollection services,
        Action<ErrorMappingOptions>? configureErrors = null)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton<ICorrelationIdAccessor, CorrelationIdAccessor>();
        services.AddOptions<ErrorMappingOptions>().Configure(options => configureErrors?.Invoke(options));

        return services;
    }

    public static IApplicationBuilder UseClippyJobsHosting(this IApplicationBuilder app)
    {
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseSerilogRequestLogging();
        app.UseMiddleware<ErrorHandlingMiddleware>();
        app.UseStatusCodePages(StatusCodeProblemDetails.WriteAsync);

        return app;
    }
}
