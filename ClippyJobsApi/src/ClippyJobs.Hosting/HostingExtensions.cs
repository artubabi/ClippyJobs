using ClippyJobs.Hosting.Correlation;
using ClippyJobs.Hosting.ErrorHandling;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace ClippyJobs.Hosting;

public static class HostingExtensions
{
    /// <summary>Registers the correlation id accessor and the exception mappings of the host.</summary>
    public static IServiceCollection AddClippyJobsHosting(
        this IServiceCollection services,
        Action<ErrorMappingOptions>? configureErrors = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHttpContextAccessor();
        services.AddSingleton<ICorrelationIdAccessor, CorrelationIdAccessor>();
        services.AddOptions<ErrorMappingOptions>().Configure(options => configureErrors?.Invoke(options));

        return services;
    }

    /// <summary>
    /// Adds the shared pipeline start: correlation id, request logging, error handling and ProblemDetails for
    /// 401/403/429. Call it before all other middleware.
    /// </summary>
    /// <remarks>
    /// The correlation id comes first so that every log line and every error body carries it. Request logging sits
    /// outside the error handling, so it logs the final status code (500 for unhandled exceptions).
    /// </remarks>
    public static IApplicationBuilder UseClippyJobsHosting(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseSerilogRequestLogging();
        app.UseMiddleware<ErrorHandlingMiddleware>();
        app.UseStatusCodePages(StatusCodeProblemDetails.WriteAsync);

        return app;
    }
}
