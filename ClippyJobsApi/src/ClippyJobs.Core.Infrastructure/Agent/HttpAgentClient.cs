using System.Net;
using System.Net.Http.Json;
using ClippyJobs.Core.Domain.Screening;
using ClippyJobs.Hosting.Correlation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;

namespace ClippyJobs.Core.Infrastructure.Agent;

public class HttpAgentClient(
    HttpClient http,
    IOptions<AgentServiceOptions> options,
    ICorrelationIdAccessor correlation,
    ILogger<HttpAgentClient> logger) : IAgentClient
{
    public const string ServiceKeyHeader = "X-Service-Key";
    public const string CorrelationHeader = "X-Correlation-Id";

    public async Task StartRunAsync(Guid runId, ScreeningMode mode, string canaryToken, AgentRunLimits limits, CancellationToken cancellationToken)
    {
        var apiKey = options.Value.ApiKey;
        if (http.BaseAddress is null || string.IsNullOrWhiteSpace(apiKey))
        {
            throw new AgentUnavailableException("The agent service address or key is not configured.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "runs")
        {
            Content = JsonContent.Create(new
            {
                runId,
                mode = mode.ToString(),
                canaryToken,
                maxTurns = limits.MaxTurns,
                maxBudgetUsd = limits.MaxBudgetUsd,
            }),
        };
        request.Headers.Add(ServiceKeyHeader, apiKey);
        if (!string.IsNullOrEmpty(correlation.CorrelationId))
        {
            request.Headers.Add(CorrelationHeader, correlation.CorrelationId);
        }

        // Polly reports a timed-out attempt, the total time-out and an open circuit as ExecutionRejectedException subclasses.
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or ExecutionRejectedException or TaskCanceledException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "The agent service could not be reached for run {RunId}", runId);
            throw new AgentUnavailableException("The agent service could not be reached.", exception);
        }

        using (response)
        {
            // A retry after a lost response finds the run already started: that is success.
            if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Conflict)
            {
                return;
            }

            logger.LogError("The agent service refused run {RunId} with status {StatusCode}", runId, (int)response.StatusCode);
            throw new AgentUnavailableException($"The agent service answered with status {(int)response.StatusCode}.");
        }
    }
}
