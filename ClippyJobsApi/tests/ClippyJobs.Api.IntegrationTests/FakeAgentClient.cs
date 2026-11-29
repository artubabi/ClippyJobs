using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Api.IntegrationTests;

/// <summary>Stands in for the agent service. The test drives the agent endpoints itself with an agent token.</summary>
public sealed class FakeAgentClient : IAgentClient
{
    public sealed record StartedRun(Guid RunId, ScreeningMode Mode, string CanaryToken, AgentRunLimits Limits);

    private readonly List<StartedRun> _started = [];

    public bool Unavailable { get; set; }

    public AgentStatus Status { get; set; } = AgentStatus.Ready;

    /// <summary>Plays the agent for a started run, e.g. submits an assessment and completes it. The test that sets it resets it.</summary>
    public Func<StartedRun, Task>? OnStart { get; set; }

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

    public async Task StartRunAsync(Guid runId, ScreeningMode mode, string canaryToken, AgentRunLimits limits, CancellationToken cancellationToken)
    {
        if (Unavailable)
        {
            throw new AgentUnavailableException("The agent service answered with status 503.");
        }

        var started = new StartedRun(runId, mode, canaryToken, limits);
        lock (_started)
        {
            _started.Add(started);
        }

        if (OnStart is { } onStart)
        {
            await onStart(started);
        }
    }

    public Task<AgentStatus> GetStatusAsync(CancellationToken cancellationToken) => Task.FromResult(Status);
}
