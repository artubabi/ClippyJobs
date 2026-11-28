namespace ClippyJobs.Core.Domain.Screening;

public sealed record AgentRunLimits(int MaxTurns, decimal MaxBudgetUsd);

/// <summary>The agent service could not accept the run (not reachable, not configured, refused).</summary>
public class AgentUnavailableException(string message, Exception? innerException = null) : Exception(message, innerException);

public interface IAgentClient
{
    /// <exception cref="AgentUnavailableException">The agent did not accept the run.</exception>
    Task StartRunAsync(Guid runId, ScreeningMode mode, string canaryToken, AgentRunLimits limits, CancellationToken cancellationToken);

    /// <summary>Asks the agent service whether it can take a run. Never throws for an agent that is down or misconfigured.</summary>
    Task<AgentStatus> GetStatusAsync(CancellationToken cancellationToken);
}
