using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Api.IntegrationTests;

/// <summary>Stands in for the agent service. The test drives the agent endpoints itself with an agent token.</summary>
public sealed class FakeAgentClient : IAgentClient
{
    public sealed record StartedRun(Guid RunId, ScreeningMode Mode, string CanaryToken, AgentRunLimits Limits);

    private readonly List<StartedRun> _started = [];

    public bool Unavailable { get; set; }

    public AgentStatus Status { get; set; } = AgentStatus.Ready;

    public IReadOnlyList<StartedRun> Started
    {
        get
        {
            lock (_started)
            {
                return [.. _started];
            }
        }
    }

    public Task StartRunAsync(Guid runId, ScreeningMode mode, string canaryToken, AgentRunLimits limits, CancellationToken cancellationToken)
    {
        if (Unavailable)
        {
            throw new AgentUnavailableException("The agent service answered with status 503.");
        }

        lock (_started)
        {
            _started.Add(new StartedRun(runId, mode, canaryToken, limits));
        }

        return Task.CompletedTask;
    }

    public Task<AgentStatus> GetStatusAsync(CancellationToken cancellationToken) => Task.FromResult(Status);
}
