using System.Net;
using System.Text.Json;
using ClippyJobs.Api.Authentication;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Api.IntegrationTests;

[Collection(ApiHostDefinition.Name)]
public class AgentStatusEndpointsTests(ClippyJobsApiFactory factory)
{
    [Theory]
    [InlineData(AgentStatus.Ready, "Ready")]
    [InlineData(AgentStatus.NotConfigured, "NotConfigured")]
    [InlineData(AgentStatus.Unreachable, "Unreachable")]
    public async Task Relays_the_agent_status_and_nothing_else(AgentStatus status, string expected)
    {
        factory.Agent.Status = status;
        try
        {
            using var recruiter = factory.CreateAuthenticatedClient([PolicyNames.Recruiter]);
            using var response = await recruiter.GetAsync("/agent-status", CancellationToken.None);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken.None));
            var property = Assert.Single(body.RootElement.EnumerateObject());
            Assert.Equal("status", property.Name);
            Assert.Equal(expected, property.Value.GetString());
        }
        finally
        {
            factory.Agent.Status = AgentStatus.Ready;
        }
    }

    [Fact]
    public async Task Is_for_the_recruiter_only()
    {
        using var anonymous = factory.CreateClient();
        using var agent = factory.CreateAuthenticatedClient([PolicyNames.Agent]);

        using var withoutToken = await anonymous.GetAsync("/agent-status", CancellationToken.None);
        using var withAgentToken = await agent.GetAsync("/agent-status", CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, withoutToken.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, withAgentToken.StatusCode);
    }
}
