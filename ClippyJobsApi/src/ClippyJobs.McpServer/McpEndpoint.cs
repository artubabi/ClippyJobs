using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading.RateLimiting;
using ClippyJobs.Common.RateLimiting;
using ClippyJobs.McpServer.Api;
using ClippyJobs.McpServer.Documentation;
using ClippyJobs.McpServer.Security;
using ClippyJobs.McpServer.Tools;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;

namespace ClippyJobs.McpServer;

public static class McpEndpoint
{
    public const string Path = "/mcp";
    public const string RateLimitPolicy = "McpTools";
    public const string TotalRateLimitPolicy = "McpTotal";
    public const string TimeoutPolicy = "Mcp";

    private static readonly TimeSpan ApiAttemptTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ApiTotalTimeout = TimeSpan.FromSeconds(15);

    public static IServiceCollection AddClippyJobsMcpServer(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<McpServerSettings>()
            .Bind(configuration.GetSection(McpServerSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<RecruiterTokenAccessor>();
        services.AddSingleton<ToolResults>();
        services.AddTransient<ApiTool>();
        services.AddTransient<ReadOnlyGuardHandler>();
        services.AddSingleton(provider => DocumentationLibrary.Load(DocumentationRoot(configuration)));

        services.AddHttpClient<ClippyJobsApiClient>((provider, client) =>
            {
                client.BaseAddress = provider.GetRequiredService<IOptions<McpServerSettings>>().Value.ApiBaseUrl;
                client.Timeout = Timeout.InfiniteTimeSpan;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
            // The default HTTP client logging puts the raw header values (the recruiter's token) into the structured log state at Trace level,
            // even where the message shows them redacted. The API client logs its calls itself.
            .RemoveAllLoggers()
            .AddHttpMessageHandler<ReadOnlyGuardHandler>()
            .AddStandardResilienceHandler(ConfigureResilience);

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

    // GET is safe to repeat, so connection failures, time-outs and 502/503/504 are retried twice. Every other answer, a 403 or 404 above all, is final.
    private static void ConfigureResilience(HttpStandardResilienceOptions options)
    {
        options.AttemptTimeout.Timeout = ApiAttemptTimeout;
        options.TotalRequestTimeout.Timeout = ApiTotalTimeout;
        options.CircuitBreaker.SamplingDuration = ApiAttemptTimeout * 2;
        options.Retry.MaxRetryAttempts = 2;
        options.Retry.ShouldHandle = arguments => ValueTask.FromResult(
            arguments.Outcome.Exception is HttpRequestException or Polly.Timeout.TimeoutRejectedException
            || arguments.Outcome.Result?.StatusCode is System.Net.HttpStatusCode.BadGateway or System.Net.HttpStatusCode.ServiceUnavailable or System.Net.HttpStatusCode.GatewayTimeout);
    }
}
