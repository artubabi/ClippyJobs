using System.Net;
using ClippyJobs.Hosting.Correlation;
using ClippyJobs.Hosting.ErrorHandling;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using IPNetwork = System.Net.IPNetwork;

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
        services.AddOptions<ForwardedHeadersOptions>().Configure<IConfiguration>(ConfigureForwardedHeaders);

        return services;
    }

    public static IApplicationBuilder UseClippyJobsHosting(this IApplicationBuilder app)
    {
        app.UseForwardedHeaders();
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseSerilogRequestLogging(options => options.Logger = app.ApplicationServices.GetService<Serilog.ILogger>() ?? Log.Logger);
        app.UseMiddleware<ErrorHandlingMiddleware>();
        app.UseStatusCodePages(StatusCodeProblemDetails.WriteAsync);

        return app;
    }

    private static void ConfigureForwardedHeaders(ForwardedHeadersOptions options, IConfiguration configuration)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
        options.ForwardLimit = 1;
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();

        var proxies = configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];
        if (proxies.Length > 0)
        {
            foreach (var proxy in proxies)
            {
                options.KnownProxies.Add(IPAddress.Parse(proxy));
            }

            return;
        }

        options.KnownIPNetworks.Add(IPNetwork.Parse("127.0.0.0/8"));
        options.KnownIPNetworks.Add(IPNetwork.Parse("10.0.0.0/8"));
        options.KnownIPNetworks.Add(IPNetwork.Parse("172.16.0.0/12"));
        options.KnownIPNetworks.Add(IPNetwork.Parse("192.168.0.0/16"));
    }
}
