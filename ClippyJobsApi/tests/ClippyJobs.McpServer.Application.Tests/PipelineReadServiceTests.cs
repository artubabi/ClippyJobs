using System.Text.Json;

namespace ClippyJobs.McpServer.Application.Tests;

public class PipelineReadServiceTests
{
    private static readonly Guid PostingId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    [Fact]
    public async Task The_summary_has_all_six_stages_in_pipeline_order_and_the_total()
    {
        var api = new FakeRecruiterApi()
            .Json($"job-postings/{PostingId}", """{"title":"Backend","status":"Published"}""")
            .Json("dashboard", $$"""{"pipeline":[{"jobPostingId":"{{PostingId}}","stages":[{"stage":"New","count":3},{"stage":"Offer","count":1}]},{"jobPostingId":"{{Guid.NewGuid()}}","stages":[{"stage":"New","count":9}]}]}""");

        var data = Data(await Service(api).SummaryAsync(PostingId, CancellationToken.None));

        Assert.Equal(4, data.GetProperty("total").GetInt32());
        Assert.Equal(["New", "Assessed", "Shortlisted", "Interviewed", "Offer", "Rejected"], data.GetProperty("stages").EnumerateObject().Select(p => p.Name));
        Assert.Equal(3, data.GetProperty("stages").GetProperty("New").GetInt32());
        Assert.Equal(0, data.GetProperty("stages").GetProperty("Rejected").GetInt32());
        Assert.Equal("Backend", data.GetProperty("title").GetString());
    }

    [Fact]
    public async Task A_draft_without_a_dashboard_row_counts_zero()
    {
        var api = new FakeRecruiterApi()
            .Json($"job-postings/{PostingId}", """{"title":"Draft","status":"Draft"}""")
            .Json("dashboard", """{"pipeline":[]}""");

        var data = Data(await Service(api).SummaryAsync(PostingId, CancellationToken.None));

        Assert.Equal(0, data.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task An_unknown_posting_is_a_tool_error_and_the_dashboard_is_not_read()
    {
        var api = new FakeRecruiterApi().Fails($"job-postings/{PostingId}", System.Net.HttpStatusCode.NotFound, "job_posting.not_found");

        var output = await Service(api).SummaryAsync(PostingId, CancellationToken.None);

        Assert.True(output.IsError);
        Assert.Equal([$"job-postings/{PostingId}"], api.Requests);
    }

    [Fact]
    public async Task A_stage_filter_goes_into_the_query()
    {
        var api = new FakeRecruiterApi().Json($"job-postings/{PostingId}/applications?stage=Shortlisted", "[]");

        var output = await Service(api).ListApplicationsAsync(PostingId, Domain.ApplicationStage.Shortlisted, CancellationToken.None);

        Assert.False(output.IsError);
    }

    private static PipelineReadService Service(FakeRecruiterApi api)
    {
        var results = FakeRecruiterApi.Results();
        return new PipelineReadService(new ApiReader(api, results), results);
    }

    private static JsonElement Data(ToolOutput output)
    {
        Assert.False(output.IsError, output.Text);
        return JsonDocument.Parse(output.Text).RootElement.GetProperty("data");
    }
}
