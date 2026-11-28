using System.Net;
using ClippyJobs.Core.Domain.Screening;
using ClippyJobs.Core.Infrastructure.Agent;

namespace ClippyJobs.Core.Infrastructure.Tests.Agent;

public class AgentHealthTests
{
    [Theory]
    [InlineData("""{"status":"ok","model":"configured"}""", AgentStatus.Ready)]
    [InlineData("""{"status":"ok","model":"unconfigured"}""", AgentStatus.NotConfigured)]
    [InlineData("""{"model":"unconfigured","status":"ok","extra":1}""", AgentStatus.NotConfigured)]
    [InlineData("""{"status":"ok","model":"something-else"}""", AgentStatus.Unreachable)]
    [InlineData("""{"status":"degraded","model":"configured"}""", AgentStatus.Unreachable)]
    [InlineData("""{"status":"ok"}""", AgentStatus.Unreachable)]
    [InlineData("""{"status":"ok","model":1}""", AgentStatus.Unreachable)]
    [InlineData("""["ok"]""", AgentStatus.Unreachable)]
    [InlineData("""<html>proxy error</html>""", AgentStatus.Unreachable)]
    [InlineData("", AgentStatus.Unreachable)]
    public void Maps_the_answer_of_a_successful_health_call(string body, AgentStatus expected)
    {
        Assert.Equal(expected, AgentHealth.StatusOf(HttpStatusCode.OK, body));
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public void Any_other_status_means_unreachable(HttpStatusCode status)
    {
        Assert.Equal(AgentStatus.Unreachable, AgentHealth.StatusOf(status, """{"status":"ok","model":"configured"}"""));
    }
}
