using ClippyJobs.Common.Abstractions;
using ClippyJobs.Common.TokenExchange;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Core.Domain.Dashboard;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using ClippyJobs.Core.Infrastructure.Agent;
using ClippyJobs.Core.Infrastructure.Assistant;
using ClippyJobs.Core.Application.Assistant;
using ClippyJobs.Core.Domain.Assistant;
using ClippyJobs.Core.Infrastructure.Auditing;
using ClippyJobs.Core.Infrastructure.Cv;
using ClippyJobs.Core.Infrastructure.Persistence;
using ClippyJobs.Core.Infrastructure.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Polly;
using Polly.Timeout;
using System.Net;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Core.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddClippyJobsInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<ICurrentActorAccessor, CurrentActorAccessor>();
        services.AddScoped<AuditSaveChangesInterceptor>();

        services.AddDbContext<ClippyJobsDbContext>((serviceProvider, options) => options
            .UseSqlServer(configuration.GetConnectionString("ClippyJobs"))
            .AddInterceptors(serviceProvider.GetRequiredService<AuditSaveChangesInterceptor>()));

        services.AddScoped<IUnitOfWork>(serviceProvider => serviceProvider.GetRequiredService<ClippyJobsDbContext>());
        services.AddScoped(typeof(IRepository<>), typeof(EfRepository<>));
        services.AddScoped<IJobPostingRepository, JobPostingRepository>();
        services.AddScoped<ICandidateRepository, CandidateRepository>();
        services.AddScoped<IApplicationRepository, ApplicationRepository>();
        services.AddScoped<IPipelineReader, PipelineReader>();
        services.AddScoped<IScreeningRunRepository, ScreeningRunRepository>();
        services.AddScoped<IScreeningCvReader, ScreeningCvReader>();
        services.AddScoped<IScreeningReader, ScreeningReader>();
        services.AddScoped<IFairnessAuditRepository, FairnessAuditRepository>();
        services.AddScoped<IAuditRunReader, AuditRunReader>();
        services.AddScoped<IAuditTrailReader, AuditTrailReader>();
        services.AddScoped<IDashboardReader, DashboardReader>();

        services.Configure<CvLimits>(configuration.GetSection("CvLimits"));
        services.AddSingleton<ICvTextExtractor, PdfCvTextExtractor>();
        services.AddSingleton<ICvSanitizer, RuleBasedCvSanitizer>();

        services.Configure<AgentServiceOptions>(configuration.GetSection("AgentService"));
        services.AddAgentClient();
        services.AddOptions<AssistantOptions>()
            .Bind(configuration.GetSection(AssistantOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddAssistantClient();
        services.AddAssistantTokenExchange(configuration);

        return services;
    }

    /// <summary>
    /// The assistant's client: no resilience handler (a retried question costs twice) and no default HTTP logging,
    /// which would put the raw header values, the recruiter's exchanged token among them, into the log state at Trace level.
    /// </summary>
    public static IHttpClientBuilder AddAssistantClient(this IServiceCollection services) =>
        services.AddHttpClient<IAssistantClient, HttpAssistantClient>((serviceProvider, client) =>
            {
                SetAgentAddress(serviceProvider, client);
                client.Timeout = TimeSpan.FromSeconds(serviceProvider.GetRequiredService<IOptions<AssistantOptions>>().Value.RequestTimeoutSeconds);
                client.MaxResponseContentBufferSize = HttpAssistantClient.MaxResponseBytes;
            })
            .RemoveAllLoggers();

    /// <summary>
    /// The exchange of the recruiter's token for one of the MCP server (ADR-019). One attempt with a short time-out: together with the agent status
    /// call it must fit between the largest <see cref="AssistantOptions.RequestTimeoutSeconds"/> and the read time-out of nginx.
    /// </summary>
    public static IHttpClientBuilder AddAssistantTokenExchange(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddTransient<IAssistantTokenExchange, AssistantTokenExchange>();
        return services.AddTokenExchangeClient(configuration, settings =>
            {
                settings.TokenEndpoint = new Uri("https://idp:8443/connect/token");
                settings.ClientId = "clippyjobs-api";
                settings.Audience = "clippyjobs-mcp";
                settings.Scope = "mcp:read";
            })
            .ConfigureHttpClient(client => client.Timeout = TimeSpan.FromSeconds(2));
    }

    /// <summary>Registers the typed agent client with its resilience pipeline. Public so tests can run the real pipeline.</summary>
    public static IHttpClientBuilder AddAgentClient(this IServiceCollection services)
    {
        services.AddHttpClient(HttpAgentClient.StatusClientName, (serviceProvider, client) =>
            {
                SetAgentAddress(serviceProvider, client);
                client.Timeout = HttpAgentClient.StatusTimeout;
                client.MaxResponseContentBufferSize = 4096;
            });

        var builder = services.AddHttpClient<IAgentClient, HttpAgentClient>(SetAgentAddress);
        builder.AddStandardResilienceHandler(resilience =>
            {
                resilience.AttemptTimeout.Timeout = TimeSpan.FromSeconds(10);
                resilience.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(30);
                resilience.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(30);
                resilience.Retry.MaxRetryAttempts = 2;
                resilience.Retry.Delay = TimeSpan.FromMilliseconds(500);
                resilience.Retry.BackoffType = DelayBackoffType.Exponential;

                // The agent answers 503 when it is not configured and 500 for its own bugs. Neither heals by retrying.
                resilience.Retry.ShouldHandle = arguments => ValueTask.FromResult(
                    arguments.Outcome.Exception is HttpRequestException or TimeoutRejectedException
                    || arguments.Outcome.Result is { StatusCode: HttpStatusCode.RequestTimeout or HttpStatusCode.BadGateway or HttpStatusCode.GatewayTimeout });
            });
        return builder;
    }

    private static void SetAgentAddress(IServiceProvider serviceProvider, HttpClient client)
    {
        var baseUrl = serviceProvider.GetRequiredService<IOptions<AgentServiceOptions>>().Value.BaseUrl;
        if (Uri.TryCreate(baseUrl?.TrimEnd('/') + "/", UriKind.Absolute, out var address) && !string.IsNullOrWhiteSpace(baseUrl))
        {
            client.BaseAddress = address;
        }
    }
}
