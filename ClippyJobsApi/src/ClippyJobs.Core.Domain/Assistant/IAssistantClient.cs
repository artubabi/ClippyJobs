namespace ClippyJobs.Core.Domain.Assistant;

public sealed record AssistantMessage(string Role, string Content);

/// <summary><paramref name="TimeoutSeconds"/> is the time limit the agent must keep (arc42 8.4.4).</summary>
public sealed record AssistantQuestion(IReadOnlyList<AssistantMessage> Messages, string Language, int TimeoutSeconds);

public sealed record AssistantSource(string Kind, string Label, string Target);

/// <summary>
/// The agent's answer to one question (arc42 5.3). <paramref name="Limit"/> names the limit that ended it early, if any;
/// <paramref name="CostUsd"/> is null when the agent could not know it (a time-out).
/// </summary>
public sealed record AssistantAnswer(string Answer, IReadOnlyList<AssistantSource> Sources, string? Limit, int Turns, decimal? CostUsd);

public enum AssistantFailure
{
    AgentUnavailable,
    ToolsUnavailable,
    TokenExchangeFailed,
    AnswerWithheld,
    Timeout,
}

/// <summary>The assistant gave no answer. Carries the reason, never model output.</summary>
public class AssistantFailedException(AssistantFailure reason, Exception? innerException = null)
    : Exception($"The assistant gave no answer: {reason}.", innerException)
{
    public AssistantFailure Reason { get; } = reason;
}

public interface IAssistantClient
{
    /// <summary>Asks the agent's assistant (arc42 5.3) with the token of <see cref="IAssistantTokenExchange"/>, which the agent forwards to the MCP server.</summary>
    /// <exception cref="AssistantFailedException">The agent gave no answer.</exception>
    Task<AssistantAnswer> AskAsync(AssistantQuestion question, string mcpToken, CancellationToken cancellationToken);
}
