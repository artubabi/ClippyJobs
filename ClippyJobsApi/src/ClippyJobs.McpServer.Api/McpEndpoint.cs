using System.Threading.RateLimiting;
using ClippyJobs.Common.RateLimiting;
using ClippyJobs.McpServer.Api.Security;
using ClippyJobs.McpServer.Infrastructure;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.Extensions.Options;

namespace ClippyJobs.McpServer.Api;

public static class McpEndpoint
{
    public const string Path = "/mcp";
    public const string RateLimitPolicy = "McpTools";
    public const string TotalRateLimitPolicy = "McpTotal";
    public const string TimeoutPolicy = "Mcp";

    public static IServiceCollection AddMcpEndpoint(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddTokenBucketPolicies(configuration, RecruiterPartition.KeyFor, [new RateLimitPolicy(RateLimitPolicy, 30, 1, 2)]);
        // The sub is chosen by the caller, so the per-recruiter bucket only paces well-behaved clients; this ceiling caps all /mcp requests together.
        services.AddGlobalTokenBucket(
            configuration,
            new RateLimitPolicy(TotalRateLimitPolicy, 120, 4, 1),
            context => context.Request.Path.StartsWithSegments(Path, StringComparison.OrdinalIgnoreCase));
        services.AddRequestTimeouts();
        services.AddOptions<RequestTimeoutOptions>().Configure<IOptions<McpServerSettings>>((options, settings) =>
            options.AddPolicy(TimeoutPolicy, TimeSpan.FromSeconds(settings.Value.RequestTimeoutSeconds)));
        services.AddHealthChecks();

        return services;
    }

    public static IEndpointRouteBuilder MapClippyJobsMcp(this IEndpointRouteBuilder app)
    {
        app.MapHealthChecks("/health");
        app.MapMcp(Path).RequireRateLimiting(RateLimitPolicy).WithRequestTimeout(TimeoutPolicy);
        return app;
    }
}
