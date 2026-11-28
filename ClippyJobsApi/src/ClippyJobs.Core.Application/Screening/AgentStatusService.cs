using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Application.Screening;

/// <summary>The agent status relay (arc42 5.2.3): <c>GET /agent-status</c> and the <c>agent</c> block of the dashboard.</summary>
public sealed record AgentStatusDto(AgentStatus Status);

public class AgentStatusService(IAgentClient agent)
{
    /// <summary>Never throws for a down agent: the client maps every failure to <see cref="AgentStatus.Unreachable"/> within its short time-out.</summary>
    public async Task<AgentStatusDto> GetAsync(CancellationToken cancellationToken) =>
        new(await agent.GetStatusAsync(cancellationToken));
}
