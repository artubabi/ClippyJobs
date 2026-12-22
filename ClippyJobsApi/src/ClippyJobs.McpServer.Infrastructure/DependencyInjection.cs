using ClippyJobs.Common.TokenExchange;
using ClippyJobs.McpServer.Application;
using ClippyJobs.McpServer.Domain.Api;
using ClippyJobs.McpServer.Domain.Documentation;
using ClippyJobs.McpServer.Domain.Pipeline;
using ClippyJobs.McpServer.Domain.Security;
using ClippyJobs.McpServer.Domain.Tools;
using ClippyJobs.McpServer.Infrastructure.Api;
using ClippyJobs.McpServer.Infrastructure.Documentation;
using ClippyJobs.McpServer.Infrastructure.Json;
using ClippyJobs.McpServer.Infrastructure.Security;
using ClippyJobs.McpServer.Infrastructure.Tools;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;

namespace ClippyJobs.McpServer.Infrastructure;

public static class DependencyInjection
{
    private static readonly TimeSpan ApiAttemptTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ApiTotalTimeout = TimeSpan.FromSeconds(15);

    public static IServiceCollection AddMcpServerInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<McpServerSettings>()
            .Bind(configuration.GetSection(McpServerSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<ApiClientSettings>()
            .Bind(configuration.GetSection(ApiClientSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<ToolLimits>()
            .Bind(configuration.GetSection(ToolLimits.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<ServiceKeySettings>()
            .Bind(configuration.GetSection(ServiceKeySettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddHttpContextAccessor();
        services.AddSingleton<RecruiterTokenAccessor>();
        services.AddSingleton<IRecruiterTokenSource>(provider => provider.GetRequiredService<RecruiterTokenAccessor>());
        services.AddSingleton<IServiceKeyVerifier, ServiceKeyVerifier>();
        services.AddSingleton<IToolResultWriter, JsonToolResultWriter>();
        services.AddSingleton<IResponseProjector, JsonResponseProjector>();
        services.AddSingleton<IPipelineReader, JsonPipelineReader>();
        services.AddSingleton<IDocumentationIndex>(_ => DocumentationLoader.Load(DocumentationRoot(configuration)));
        services.AddTransient<ReadOnlyGuardHandler>();

        services.AddTransient<IApiReader, ApiReader>();
        services.AddTransient<PostingReadService>();
        services.AddTransient<PipelineReadService>();
        services.AddTransient<ScreeningReadService>();
        services.AddTransient<FairnessReadService>();
        services.AddTransient<DocumentationReadService>();

        services.AddHttpClient<IRecruiterApi, ClippyJobsApiClient>((provider, client) =>
            {
                client.BaseAddress = provider.GetRequiredService<IOptions<ApiClientSettings>>().Value.ApiBaseUrl;
                client.Timeout = Timeout.InfiniteTimeSpan;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
            // The default HTTP client logging puts the raw header values (the exchanged token) into the structured log state at Trace level,
            // even where the message shows them redacted. The API client logs its calls itself.
            .RemoveAllLoggers()
            .AddHttpMessageHandler<ReadOnlyGuardHandler>()
            .AddStandardResilienceHandler(ConfigureResilience);

        services.AddSingleton<ExchangedTokenCache>();
        services.AddTransient<IApiTokenExchange, ApiTokenExchange>();
        services.AddTokenExchangeClient(configuration, settings =>
            {
                settings.TokenEndpoint = new Uri("http://idp:8080/connect/token");
                settings.ClientId = "clippyjobs-mcp";
                settings.Audience = "clippyjobs-api";
                settings.Scope = "api:read";
            })
            .ConfigureHttpClient(client => client.Timeout = Timeout.InfiniteTimeSpan)
            .AddStandardResilienceHandler(ConfigureResilience);

        services.AddMcpServer(options => options.ServerInfo = new() { Name = "clippyjobs-mcp", Version = "1.0.0" })
            .WithHttpTransport(options => options.Stateless = true)
            .WithTools(ToolCatalog.All())
            .WithRequestFilters(filters => filters.AddCallToolFilter(ToolCallFilter.Wrap));

        return services;
    }

    public static string DocumentationRoot(IConfiguration configuration) =>
        configuration["Mcp:DocumentationRoot"] is { Length: > 0 } root ? root : System.IO.Path.Combine(AppContext.BaseDirectory, "docs-bundle");

    // A GET is safe to repeat, and so is a token exchange (the identity provider stores no token), so connection failures, time-outs and 502/503/504 are retried twice. Every other answer, a 403 or 404 above all, is final.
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
