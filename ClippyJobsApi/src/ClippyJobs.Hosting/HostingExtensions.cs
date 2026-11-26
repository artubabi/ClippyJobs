using ClippyJobs.Hosting.Correlation;
using ClippyJobs.Hosting.ErrorHandling;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using IPNetwork = System.Net.IPNetwork;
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
        services.Configure<ForwardedHeadersOptions>(TrustPrivateNetworks);

        return services;
    }

    public static IApplicationBuilder UseClippyJobsHosting(this IApplicationBuilder app)
    {
        app.UseForwardedHeaders();
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseSerilogRequestLogging(options => options.Logger = app.ApplicationServices.GetRequiredService<Serilog.ILogger>());
        app.UseMiddleware<ErrorHandlingMiddleware>();
        app.UseStatusCodePages(StatusCodeProblemDetails.WriteAsync);

        return app;
    }

    private static void TrustPrivateNetworks(ForwardedHeadersOptions options)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        options.KnownIPNetworks.Add(IPNetwork.Parse("127.0.0.0/8"));
        options.KnownIPNetworks.Add(IPNetwork.Parse("10.0.0.0/8"));
        options.KnownIPNetworks.Add(IPNetwork.Parse("172.16.0.0/12"));
        options.KnownIPNetworks.Add(IPNetwork.Parse("192.168.0.0/16"));
    }
}
