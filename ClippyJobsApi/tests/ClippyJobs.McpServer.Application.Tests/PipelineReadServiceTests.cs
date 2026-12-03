using System.Net;
using ClippyJobs.McpServer.Domain.Pipeline;

namespace ClippyJobs.McpServer.Application.Tests;

public class PipelineReadServiceTests
{
    private static readonly Guid PostingId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private readonly RecordingWriter _writer = new();
    private readonly StubPipelineReader _pipeline = new();

    [Fact]
    public async Task The_summary_reads_the_posting_then_the_dashboard_and_writes_the_domain_summary()
    {
        var api = new FakeRecruiterApi().Ok($"job-postings/{PostingId}").Ok("dashboard");
        _pipeline.Counts = new Dictionary<string, int> { ["New"] = 3 };

        var output = await Service(api).SummaryAsync(PostingId, CancellationToken.None);

        Assert.Equal([$"job-postings/{PostingId}", "dashboard"], api.Requests);
        Assert.Equal("typed:pipeline_summary", output.Text);
        var summary = Assert.IsType<PipelineSummary>(Assert.Single(_writer.Typed));
        Assert.Equal(3, summary.Total);
        Assert.Equal("Backend", summary.Title);
    }

    [Fact]
    public async Task An_unknown_posting_stops_before_the_dashboard()
    {
        var api = new FakeRecruiterApi().Fails($"job-postings/{PostingId}", HttpStatusCode.NotFound, "job_posting.not_found");

        var output = await Service(api).SummaryAsync(PostingId, CancellationToken.None);

        Assert.Equal("error:pipeline_summary:job_posting.not_found", output.Text);
        Assert.Equal([$"job-postings/{PostingId}"], api.Requests);
    }

    [Fact]
    public async Task A_failing_dashboard_is_the_error_of_the_tool()
    {
        var api = new FakeRecruiterApi().Ok($"job-postings/{PostingId}").Fails("dashboard", HttpStatusCode.ServiceUnavailable);

        var output = await Service(api).SummaryAsync(PostingId, CancellationToken.None);

        Assert.Equal("error:pipeline_summary:upstream_error", output.Text);
    }

    [Fact]
    public async Task A_stage_filter_goes_into_the_query_and_the_answer_is_projected_to_the_application_line()
    {
        var api = new FakeRecruiterApi().Ok($"job-postings/{PostingId}/applications?stage=Shortlisted", "[]");

        var output = await Service(api).ListApplicationsAsync(PostingId, ApplicationStage.Shortlisted, CancellationToken.None);

        Assert.Equal("data:list_applications:ApplicationLine(clean([]))", output.Text);
    }

    [Fact]
    public async Task An_application_is_projected_to_the_detail_without_cv_text()
    {
        var api = new FakeRecruiterApi().Ok("applications/" + PostingId, "{}");

        var output = await Service(api).GetApplicationAsync(PostingId, CancellationToken.None);

        Assert.Equal("data:get_application:ApplicationDetail(clean({}))", output.Text);
    }

    private PipelineReadService Service(FakeRecruiterApi api) =>
        new(new FakeApiReader(api, new StubProjector(), _writer), _pipeline, new StubProjector(), _writer);
}
