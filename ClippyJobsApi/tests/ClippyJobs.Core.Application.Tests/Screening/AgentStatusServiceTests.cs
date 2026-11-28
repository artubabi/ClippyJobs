using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Application.Tests.Screening;

public class AgentStatusServiceTests
{
    private sealed class FakeAgent(AgentStatus status) : IAgentClient
    {
        public int Calls { get; private set; }

        public Task StartRunAsync(Guid runId, ScreeningMode mode, string canaryToken, AgentRunLimits limits, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<AgentStatus> GetStatusAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(status);
        }
    }

    [Theory]
    [InlineData(AgentStatus.Ready)]
    [InlineData(AgentStatus.NotConfigured)]
    [InlineData(AgentStatus.Unreachable)]
    public async Task Relays_the_status_of_the_agent_client_with_one_call(AgentStatus status)
    {
        var agent = new FakeAgent(status);

        var result = await new AgentStatusService(agent).GetAsync(CancellationToken.None);

        Assert.Equal(status, result.Status);
        Assert.Equal(1, agent.Calls);
    }
}
