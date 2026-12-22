using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClippyJobs.Common.Correlation;
using ClippyJobs.Core.Domain.Assistant;
using ClippyJobs.Core.Infrastructure.Agent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Core.Infrastructure.Assistant;

/// <summary>
/// Calls the agent's <c>POST /assistant</c> (arc42 5.3) with the service key and the exchanged token of the recruiter. No retry: a question
/// costs money, and the agent's own time limit is shorter than this client's.
/// </summary>
public class HttpAssistantClient(
    HttpClient http,
    IOptions<AgentServiceOptions> options,
    ICorrelationIdAccessor correlation,
    ILogger<HttpAssistantClient> logger) : IAssistantClient
{
    public const string RecruiterTokenHeader = "X-Recruiter-Token";
    public const int MaxResponseBytes = 64 * 1024;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<AssistantAnswer> AskAsync(AssistantQuestion question, string mcpToken, CancellationToken cancellationToken)
    {
        var apiKey = options.Value.ApiKey;
        if (http.BaseAddress is null || string.IsNullOrWhiteSpace(apiKey))
        {
            throw new AssistantFailedException(AssistantFailure.AgentUnavailable);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "assistant")
        {
            Content = JsonContent.Create(new
            {
                messages = question.Messages.Select(message => new { role = message.Role, content = message.Content }),
                language = question.Language,
                timeoutSeconds = question.TimeoutSeconds,
            }),
        };
        request.Headers.Add(HttpAgentClient.ServiceKeyHeader, apiKey);
        request.Headers.Add(RecruiterTokenHeader, mcpToken);
        if (!string.IsNullOrEmpty(correlation.CorrelationId))
        {
            request.Headers.Add(HttpAgentClient.CorrelationHeader, correlation.CorrelationId);
        }

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, cancellationToken);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("The agent did not answer the assistant question in time");
            throw new AssistantFailedException(AssistantFailure.Timeout, exception);
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning("The agent service could not be reached for an assistant question: {Reason}", exception.GetType().Name);
            throw new AssistantFailedException(AssistantFailure.AgentUnavailable, exception);
        }

        using (response)
        {
            if (response.IsSuccessStatusCode)
            {
                return await ReadAnswerAsync(response, cancellationToken);
            }

            var code = await ReadCodeAsync(response, cancellationToken);
            logger.LogWarning("The agent refused the assistant question with status {StatusCode} and code {AgentCode}", (int)response.StatusCode, code);
            throw new AssistantFailedException(
                (response.StatusCode, code) switch
                {
                    (HttpStatusCode.GatewayTimeout, _) => AssistantFailure.Timeout,
                    (_, "assistant.tools_unavailable") => AssistantFailure.ToolsUnavailable,
                    (_, "assistant.answer_withheld") => AssistantFailure.AnswerWithheld,
                    _ => AssistantFailure.AgentUnavailable,
                });
        }
    }

    private static async Task<AssistantAnswer> ReadAnswerAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var body = await response.Content.ReadFromJsonAsync<AgentAnswer>(Json, cancellationToken)
                ?? throw new AssistantFailedException(AssistantFailure.AgentUnavailable);
            return new AssistantAnswer(
                body.Answer ?? string.Empty,
                [.. (body.Sources ?? []).Where(source => source is { Kind: not null, Label: not null, Target: not null })
                    .Select(source => new AssistantSource(source.Kind!, source.Label!, source.Target!))],
                body.Limit,
                body.Turns,
                body.CostUsd);
        }
        catch (JsonException exception)
        {
            throw new AssistantFailedException(AssistantFailure.AgentUnavailable, exception);
        }
    }

    private static async Task<string?> ReadCodeAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("code", out var code)
                && code.ValueKind == JsonValueKind.String
                ? code.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record AgentSource(string? Kind, string? Label, string? Target);

    private sealed record AgentAnswer(string? Answer, IReadOnlyList<AgentSource>? Sources, string? Limit, int Turns, decimal? CostUsd);
}
