using ClippyJobs.McpServer.Domain.Pipeline;

namespace ClippyJobs.McpServer.Domain.Tests;

public class PipelineSummaryTests
{
    [Fact]
    public void All_six_stages_come_in_pipeline_order_and_a_missing_stage_counts_zero()
    {
        var summary = PipelineSummary.Of(Guid.NewGuid(), new PostingFacts("Backend", "Published"), new Dictionary<string, int> { ["Offer"] = 1, ["New"] = 3 });

        Assert.Equal(["New", "Assessed", "Shortlisted", "Interviewed", "Offer", "Rejected"], summary.Stages.Keys);
        Assert.Equal(3, summary.Stages["New"]);
        Assert.Equal(0, summary.Stages["Rejected"]);
        Assert.Equal(4, summary.Total);
        Assert.Equal("Backend", summary.Title);
    }

    [Fact]
    public void A_posting_without_applications_counts_zero()
    {
        var summary = PipelineSummary.Of(Guid.NewGuid(), new PostingFacts("Draft", "Draft"), new Dictionary<string, int>());

        Assert.Equal(0, summary.Total);
        Assert.All(summary.Stages.Values, count => Assert.Equal(0, count));
    }
}
