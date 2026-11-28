using System.Net;
using System.Text.Json;
using ClippyJobs.Core.Domain.Screening;
using ClippyJobs.Core.Infrastructure.Agent;
using ClippyJobs.Common.Correlation;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Core.Infrastructure.Tests.Agent;

public class HttpAgentClientTests
{
    private static readonly Guid RunId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return respond(request);
        }
    }

    private sealed class NoStatusClients : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => throw new NotSupportedException();
    }

    private sealed class FakeCorrelation(string? id) : ICorrelationIdAccessor
    {
        public string? CorrelationId { get; } = id;
    }

    private static HttpAgentClient Client(StubHandler handler, string? apiKey = "service-key-service-key-service-key", string? baseUrl = "http://agent:8080/", string? correlation = "corr-1") =>
        new(
            new HttpClient(handler) { BaseAddress = baseUrl is null ? null : new Uri(baseUrl) },
            new NoStatusClients(),
            Options.Create(new AgentServiceOptions { ApiKey = apiKey }),
            new FakeCorrelation(correlation),
            NullLogger<HttpAgentClient>.Instance);

    private static Task StartAsync(HttpAgentClient client) =>
        client.StartRunAsync(RunId, ScreeningMode.Shortlist, "CANARY-abcdef12", new AgentRunLimits(40, 1.5m), CancellationToken.None);

    [Fact]
    public async Task Posts_the_run_with_the_service_key_and_the_correlation_id()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Accepted));

        await StartAsync(Client(handler));

        Assert.Equal(HttpMethod.Post, handler.Request!.Method);
        Assert.Equal("http://agent:8080/runs", handler.Request.RequestUri!.ToString());
        Assert.Equal("service-key-service-key-service-key", handler.Request.Headers.GetValues("X-Service-Key").Single());
        Assert.Equal("corr-1", handler.Request.Headers.GetValues("X-Correlation-Id").Single());

        using var body = JsonDocument.Parse(handler.Body!);
        Assert.Equal(RunId, body.RootElement.GetProperty("runId").GetGuid());
        Assert.Equal("Shortlist", body.RootElement.GetProperty("mode").GetString());
        Assert.Equal("CANARY-abcdef12", body.RootElement.GetProperty("canaryToken").GetString());
        Assert.Equal(40, body.RootElement.GetProperty("maxTurns").GetInt32());
        Assert.Equal(1.5m, body.RootElement.GetProperty("maxBudgetUsd").GetDecimal());
    }

    [Fact]
    public async Task A_run_that_was_already_started_counts_as_accepted()
    {
        await StartAsync(Client(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Conflict))));
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    public async Task A_refusal_means_the_agent_is_unavailable(HttpStatusCode status)
    {
        var exception = await Assert.ThrowsAsync<AgentUnavailableException>(() => StartAsync(Client(new StubHandler(_ => new HttpResponseMessage(status)))));

        Assert.Contains(((int)status).ToString(System.Globalization.CultureInfo.InvariantCulture), exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_connection_failure_means_the_agent_is_unavailable()
    {
        var handler = new StubHandler(_ => throw new HttpRequestException("connection refused"));

        await Assert.ThrowsAsync<AgentUnavailableException>(() => StartAsync(Client(handler)));
    }

    [Fact]
    public async Task A_missing_key_or_address_means_the_agent_is_unavailable_without_a_call()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Accepted));

        await Assert.ThrowsAsync<AgentUnavailableException>(() => StartAsync(Client(handler, apiKey: null)));
        await Assert.ThrowsAsync<AgentUnavailableException>(() => StartAsync(Client(handler, baseUrl: null)));

        Assert.Null(handler.Request);
    }
}
