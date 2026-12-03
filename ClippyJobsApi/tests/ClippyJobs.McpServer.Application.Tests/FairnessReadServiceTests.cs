using ClippyJobs.McpServer.Domain.Fairness;

namespace ClippyJobs.McpServer.Application.Tests;

public class FairnessReadServiceTests
{
    [Fact]
    public async Task The_page_goes_to_the_projector()
    {
        var id = Guid.NewGuid();
        var projector = new StubProjector();
        var service = new FairnessReadService(new FakeApiReader(new FakeRecruiterApi().Ok($"fairness-audits/{id}", "audit"), projector, new RecordingWriter()), projector);

        var output = await service.GetAuditAsync(id, PairPage.Of(95, 50), CancellationToken.None);

        Assert.Equal("data:get_fairness_audit:page:95:50(clean(audit))", output.Text);
    }

    [Fact]
    public async Task The_audits_are_listed_from_their_endpoint()
    {
        var api = new FakeRecruiterApi().Ok("fairness-audits", "[]");
        var projector = new StubProjector();

        await new FairnessReadService(new FakeApiReader(api, projector, new RecordingWriter()), projector).ListAuditsAsync(CancellationToken.None);

        Assert.Equal(["fairness-audits"], api.Requests);
    }
}
