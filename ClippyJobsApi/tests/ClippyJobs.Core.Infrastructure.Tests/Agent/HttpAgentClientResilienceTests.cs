using System.Net;
using ClippyJobs.Core.Domain.Screening;
using ClippyJobs.Core.Infrastructure;
using ClippyJobs.Core.Infrastructure.Agent;
using ClippyJobs.Hosting.Correlation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Core.Infrastructure.Tests.Agent;

/// <summary>Runs the client through the production resilience pipeline, which turns time-outs and open circuits into Polly exceptions.</summary>
public class HttpAgentClientResilienceTests
{
    private sealed class CountingHandler(Func<CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            return respond(cancellationToken);
        }
    }

    private sealed class NoCorrelation : ICorrelationIdAccessor
    {
        public string? CorrelationId => null;
    }

    private static ServiceProvider Build(CountingHandler handler, Action<HttpStandardResilienceOptions> tune)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ICorrelationIdAccessor, NoCorrelation>();
        services.Configure<AgentServiceOptions>(options =>
        {
            options.BaseUrl = "http://agent:8080";
            options.ApiKey = "service-key-service-key-service-key";
        });
        services.AddAgentClient().ConfigurePrimaryHttpMessageHandler(() => handler);
        services.Configure<HttpStandardResilienceOptions>("IAgentClient-standard", tune);
        return services.BuildServiceProvider();
    }

    private static Task StartAsync(ServiceProvider provider) =>
        provider.GetRequiredService<IAgentClient>().StartRunAsync(Guid.NewGuid(), ScreeningMode.Shortlist, "CANARY-abcdef12", new AgentRunLimits(40, 1m), CancellationToken.None);

    private static void Fast(HttpStandardResilienceOptions options)
    {
        options.AttemptTimeout.Timeout = TimeSpan.FromMilliseconds(100);
        options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(2);
        options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(10);
        options.Retry.Delay = TimeSpan.FromMilliseconds(5);
    }

    [Fact]
    public async Task An_agent_that_answers_too_slowly_means_the_agent_is_unavailable()
    {
        var handler = new CountingHandler(async token =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.Accepted);
        });
        await using var provider = Build(handler, Fast);

        await Assert.ThrowsAsync<AgentUnavailableException>(() => StartAsync(provider));

        Assert.True(handler.Calls >= 1);
    }

    [Fact]
    public async Task An_open_circuit_means_the_agent_is_unavailable()
    {
        var handler = new CountingHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway)));
        await using var provider = Build(handler, options =>
        {
            Fast(options);
            options.Retry.MaxRetryAttempts = 1;
            options.CircuitBreaker.MinimumThroughput = 2;
            options.CircuitBreaker.FailureRatio = 0.5;
            options.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(30);
        });

        // The attempt and its one retry are the two failures that open the circuit.
        await Assert.ThrowsAsync<AgentUnavailableException>(() => StartAsync(provider));
        var callsBefore = handler.Calls;

        await Assert.ThrowsAsync<AgentUnavailableException>(() => StartAsync(provider));

        Assert.Equal(callsBefore, handler.Calls);
    }

    [Fact]
    public async Task A_server_error_is_not_retried()
    {
        var handler = new CountingHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));
        await using var provider = Build(handler, Fast);

        await Assert.ThrowsAsync<AgentUnavailableException>(() => StartAsync(provider));

        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task A_bad_gateway_is_retried()
    {
        var handler = new CountingHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway)));
        await using var provider = Build(handler, Fast);

        await Assert.ThrowsAsync<AgentUnavailableException>(() => StartAsync(provider));

        Assert.Equal(3, handler.Calls);
    }
}
