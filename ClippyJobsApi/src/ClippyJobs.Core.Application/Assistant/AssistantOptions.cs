using System.ComponentModel.DataAnnotations;

namespace ClippyJobs.Core.Application.Assistant;

/// <summary>
/// The <c>Assistant</c> section: limits of a chat request and the wait for the agent's answer (arc42 7.2, values in 8.4.4).
/// Validated at start-up, so the time-out chain agent &lt; API &lt; nginx holds.
/// </summary>
public sealed class AssistantOptions
{
    public const string SectionName = "Assistant";

    /// <summary>The agent is asked to stop this much earlier than the API stops waiting.</summary>
    public const int AgentMarginSeconds = 5;

    /// <summary>The <c>proxy_read_timeout</c> of nginx for <c>/api/assistant/chat</c>; the API's wait must stay below it.</summary>
    public const int NginxReadTimeoutSeconds = 120;

    /// <summary>The agent's own caps (<c>MAX_MESSAGES</c>, <c>MAX_MESSAGE_LENGTH</c>) are the upper bounds.</summary>
    [Range(1, 20)]
    public int MaxMessages { get; set; } = 20;

    [Range(1, 2000)]
    public int MaxMessageLength { get; set; } = 2000;

    [Range(AgentMarginSeconds + 1, NginxReadTimeoutSeconds - AgentMarginSeconds)]
    public int RequestTimeoutSeconds { get; set; } = 90;

    /// <summary>The time limit the API sends with a question, so the agent ends it before the API gives up.</summary>
    public int AgentTimeoutSeconds => RequestTimeoutSeconds - AgentMarginSeconds;
}
