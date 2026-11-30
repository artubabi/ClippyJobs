using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading.RateLimiting;
using ClippyJobs.Common.RateLimiting;
using ClippyJobs.McpServer.Application;
using ClippyJobs.McpServer.Domain;
using ClippyJobs.McpServer.Infrastructure;
using ClippyJobs.McpServer.Api.Security;
using ClippyJobs.McpServer.Api.Tools;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.Extensions.Options;

namespace ClippyJobs.McpServer.Api;

public static class McpEndpoint
{
    public const string Path = "/mcp";
    public const string RateLimitPolicy = "McpTools";
    public const string TotalRateLimitPolicy = "McpTotal";
    public const string TimeoutPolicy = "Mcp";

    public static IServiceCollection AddClippyJobsMcpServer(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<McpServerSettings>()
            .Bind(configuration.GetSection(McpServerSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<ToolLimits>()
            .Bind(configuration.GetSection(ToolLimits.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddHttpContextAccessor();
        services.AddSingleton<RecruiterTokenAccessor>();
        services.AddSingleton<IRecruiterTokenSource>(provider => provider.GetRequiredService<RecruiterTokenAccessor>());
        services.AddMcpServerApplication();
        services.AddMcpServerInfrastructure(configuration, DocumentationRoot(configuration));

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

        services.AddMcpServer(options => options.ServerInfo = new() { Name = "clippyjobs-mcp", Version = "1.0.0" })
            .WithHttpTransport(options => options.Stateless = true)
            .WithToolsFromAssembly(typeof(McpEndpoint).Assembly, ToolJson())
            .WithRequestFilters(filters => filters.AddCallToolFilter(ToolCallFilter.Wrap));

        return services;
    }

    public static IEndpointRouteBuilder MapClippyJobsMcp(this IEndpointRouteBuilder app)
    {
        app.MapHealthChecks("/health");
        app.MapMcp(Path).RequireRateLimiting(RateLimitPolicy).WithRequestTimeout(TimeoutPolicy);
        return app;
    }

    public static string DocumentationRoot(IConfiguration configuration) =>
        configuration["Mcp:DocumentationRoot"] is { Length: > 0 } root ? root : System.IO.Path.Combine(AppContext.BaseDirectory, "docs-bundle");

    private static JsonSerializerOptions ToolJson() => new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };
}
