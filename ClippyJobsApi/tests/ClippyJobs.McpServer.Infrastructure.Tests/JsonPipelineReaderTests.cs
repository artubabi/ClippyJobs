using ClippyJobs.McpServer.Domain.Api;
using ClippyJobs.McpServer.Domain.Pipeline;
using ClippyJobs.McpServer.Infrastructure.Json;

namespace ClippyJobs.McpServer.Infrastructure.Tests;

public class JsonPipelineReaderTests
{
    private static readonly Guid PostingId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private readonly JsonPipelineReader _reader = new();

    [Fact]
    public void The_title_and_status_of_a_posting_are_read()
    {
        var facts = _reader.PostingFacts(new RawJson("""{"title":"Backend","status":"Published","other":1}"""));

        Assert.Equal(new PostingFacts("Backend", "Published"), facts);
    }

    [Fact]
    public void The_stage_counts_are_those_of_the_row_of_the_posting()
    {
        var dashboard = $$"""{"pipeline":[{"jobPostingId":"{{PostingId}}","stages":[{"stage":"New","count":3},{"stage":"Offer","count":1}]},{"jobPostingId":"{{Guid.NewGuid()}}","stages":[{"stage":"New","count":9}]}]}""";

        var counts = _reader.StageCounts(new RawJson(dashboard), PostingId);

        Assert.Equal(new Dictionary<string, int> { ["New"] = 3, ["Offer"] = 1 }, counts);
    }

    [Fact]
    public void A_posting_without_a_row_has_no_counts()
    {
        Assert.Empty(_reader.StageCounts(new RawJson("""{"pipeline":[]}"""), PostingId));
    }
}
