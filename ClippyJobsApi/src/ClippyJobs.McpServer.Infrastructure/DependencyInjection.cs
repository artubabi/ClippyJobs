using ClippyJobs.McpServer.Domain;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;

namespace ClippyJobs.McpServer.Infrastructure;

public static class DependencyInjection
{
    private static readonly TimeSpan ApiAttemptTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ApiTotalTimeout = TimeSpan.FromSeconds(15);

    public static IServiceCollection AddMcpServerInfrastructure(this IServiceCollection services, IConfiguration configuration, string documentationRoot)
    {
        services.AddOptions<ApiClientSettings>()
            .Bind(configuration.GetSection(ApiClientSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddTransient<ReadOnlyGuardHandler>();
        services.AddSingleton(_ => DocumentationLoader.Load(documentationRoot));

        services.AddHttpClient<IRecruiterApi, ClippyJobsApiClient>((provider, client) =>
            {
                client.BaseAddress = provider.GetRequiredService<IOptions<ApiClientSettings>>().Value.ApiBaseUrl;
                client.Timeout = Timeout.InfiniteTimeSpan;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
            // The default HTTP client logging puts the raw header values (the recruiter's token) into the structured log state at Trace level,
            // even where the message shows them redacted. The API client logs its calls itself.
            .RemoveAllLoggers()
            .AddHttpMessageHandler<ReadOnlyGuardHandler>()
            .AddStandardResilienceHandler(ConfigureResilience);

        return services;
    }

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
