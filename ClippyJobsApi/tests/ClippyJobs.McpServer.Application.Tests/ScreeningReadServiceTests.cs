using ClippyJobs.McpServer.Domain.Tools;

namespace ClippyJobs.McpServer.Application.Tests;

public class ScreeningReadServiceTests
{
    private static readonly Guid RunId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");

    private readonly StubProjector _projector = new();

    [Fact]
    public async Task A_run_is_written_as_the_overview_of_the_projector()
    {
        var output = await Service(new FakeRecruiterApi().Ok($"screening-runs/{RunId}")).GetRunAsync(RunId, null, CancellationToken.None);

        Assert.Equal("data:get_screening_run:overview", output.Text);
    }

    [Theory]
    [InlineData(RunOverviewProblem.UnexpectedShape, "upstream_rejected")]
    [InlineData(RunOverviewProblem.ApplicationNotInRun, "screening.application_not_found")]
    public async Task A_problem_of_the_overview_is_written_as_its_failure(RunOverviewProblem problem, string code)
    {
        _projector.Run = new RunOverviewResult(null, problem);

        var output = await Service(new FakeRecruiterApi().Ok($"screening-runs/{RunId}")).GetRunAsync(RunId, Guid.NewGuid(), CancellationToken.None);

        Assert.Equal($"error:get_screening_run:{code}", output.Text);
    }

    [Fact]
    public async Task The_budget_is_the_budget_of_the_dashboard()
    {
        var output = await Service(new FakeRecruiterApi().Ok("dashboard", "d")).GetBudgetStatusAsync(CancellationToken.None);

        Assert.Equal("data:get_budget_status:budget(clean(d))", output.Text);
    }

    [Fact]
    public async Task Runs_of_one_posting_or_of_all_postings_use_their_own_endpoint()
    {
        var postingId = Guid.NewGuid();
        var api = new FakeRecruiterApi().Ok("screening-runs").Ok($"job-postings/{postingId}/screening-runs");
        var service = Service(api);

        await service.ListRunsAsync(null, CancellationToken.None);
        await service.ListRunsAsync(postingId, CancellationToken.None);

        Assert.Equal(["screening-runs", $"job-postings/{postingId}/screening-runs"], api.Requests);
    }

    [Fact]
    public async Task The_agent_status_is_read_from_its_endpoint()
    {
        var api = new FakeRecruiterApi().Ok("agent-status");

        await Service(api).GetAgentStatusAsync(CancellationToken.None);

        Assert.Equal(["agent-status"], api.Requests);
    }

    private ScreeningReadService Service(FakeRecruiterApi api)
    {
        var writer = new RecordingWriter();
        return new ScreeningReadService(new FakeApiReader(api, _projector, writer), _projector, writer);
    }
}
