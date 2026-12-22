using System.Diagnostics;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Domain.Assistant;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Core.Application.Assistant;

/// <summary>
/// One question to the AI assistant (arc42 5.2.12). The conversation lives in the browser tab: nothing of it is stored,
/// and only metadata (outcome, duration, turns, cost) is logged.
/// </summary>
public class AssistantService(
    IAssistantClient assistant,
    IAssistantTokenExchange tokenExchange,
    AgentStatusService agentStatus,
    IOptions<AssistantOptions> options,
    ILogger<AssistantService> logger)
{
    public static readonly IReadOnlySet<string> Roles = new HashSet<string>(StringComparer.Ordinal) { "user", "assistant" };

    public static readonly IReadOnlySet<string> Languages = new HashSet<string>(StringComparer.Ordinal) { "en", "pl" };

    public async Task<AssistantChatResponse> AskAsync(AssistantChatRequest request, string recruiterToken, CancellationToken cancellationToken)
    {
        var question = Validate(request);
        var started = Stopwatch.GetTimestamp();

        if ((await agentStatus.GetAsync(cancellationToken)).Status != AgentStatus.Ready)
        {
            Log(AssistantErrorCodes.AgentUnavailable, started, 0, 0m);
            throw new FriendlyException(AssistantErrorCodes.AgentUnavailable, 502);
        }

        AssistantAnswer answer;
        try
        {
            var mcpToken = await tokenExchange.ForMcpServerAsync(recruiterToken, cancellationToken);
            answer = await assistant.AskAsync(question, mcpToken, cancellationToken);
        }
        catch (AssistantFailedException failure)
        {
            var (code, status) = failure.Reason switch
            {
                AssistantFailure.ToolsUnavailable => (AssistantErrorCodes.ToolsUnavailable, 502),
                AssistantFailure.TokenExchangeFailed => (AssistantErrorCodes.TokenExchangeFailed, 502),
                AssistantFailure.AnswerWithheld => (AssistantErrorCodes.AnswerWithheld, 502),
                AssistantFailure.Timeout => (AssistantErrorCodes.Timeout, 504),
                _ => (AssistantErrorCodes.AgentUnavailable, 502),
            };
            // The API does not learn the spend of a failed question; the agent's own log line records it.
            Log(code, started, 0, null);
            throw new FriendlyException(code, status);
        }

        Log(answer.Limit is null ? "answered" : $"limit_{answer.Limit}", started, answer.Turns, answer.CostUsd);
        return new AssistantChatResponse(
            answer.Answer,
            [.. answer.Sources.Select(source => new AssistantSourceDto(source.Kind, source.Label, source.Target))],
            answer.Limit);
    }

    private AssistantQuestion Validate(AssistantChatRequest request)
    {
        var limits = options.Value;
        var errors = new FieldErrorCollector();
        var messages = request.Messages ?? [];

        if (messages.Count == 0)
        {
            errors.Add("messages", "required");
        }
        else if (messages.Count > limits.MaxMessages)
        {
            errors.Add("messages", "too_many");
        }
        else
        {
            for (var index = 0; index < messages.Count; index++)
            {
                var message = messages[index];
                if (message?.Role is null || !Roles.Contains(message.Role))
                {
                    errors.Add($"messages[{index}].role", "invalid");
                }

                if (string.IsNullOrWhiteSpace(message?.Content))
                {
                    errors.Add($"messages[{index}].content", "required");
                }
                else if (message.Content.Length > limits.MaxMessageLength)
                {
                    errors.Add($"messages[{index}].content", "too_long");
                }
            }

            if (messages[^1]?.Role != "user")
            {
                errors.Add("messages", "last_must_be_user");
            }
        }

        if (request.Language is null || !Languages.Contains(request.Language))
        {
            errors.Add("language", "invalid");
        }

        errors.ThrowIfAny(AssistantErrorCodes.InvalidRequest);
        return new AssistantQuestion(
            [.. messages.Select(message => new AssistantMessage(message!.Role!, message.Content!))],
            request.Language!,
            limits.AgentTimeoutSeconds);
    }

    private void Log(string outcome, long started, int turns, decimal? costUsd) =>
        logger.LogInformation(
            "Assistant question ended with {AssistantOutcome} after {DurationMs} ms, {Turns} turns, {CostUsd} USD (null: not known to the API)",
            outcome,
            (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            turns,
            costUsd);
}
