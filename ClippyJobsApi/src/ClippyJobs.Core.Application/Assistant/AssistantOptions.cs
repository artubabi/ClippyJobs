namespace ClippyJobs.Core.Application.Assistant;

/// <summary>The <c>Assistant</c> section: limits of a chat request and the wait for the agent's answer (arc42 7.2, 8.4.4).</summary>
public sealed class AssistantOptions
{
    public const string SectionName = "Assistant";

    public int MaxMessages { get; set; } = 20;

    public int MaxMessageLength { get; set; } = 2000;

    /// <summary>Above the agent's time limit of a question, below the read timeout of nginx for the chat path.</summary>
    public int RequestTimeoutSeconds { get; set; } = 90;
}
