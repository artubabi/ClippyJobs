namespace ClippyJobs.Core.Domain.Screening;

/// <summary>Whether the agent service can take a run. Meaning of the values: arc42 5.2.3.</summary>
public enum AgentStatus
{
    Ready,
    NotConfigured,
    Unreachable,
}
