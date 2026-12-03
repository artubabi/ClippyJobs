using ClippyJobs.McpServer.Domain.Api;

namespace ClippyJobs.McpServer.Domain.Pipeline;

public interface IPipelineReader
{
    PostingFacts PostingFacts(RawJson posting);

    IReadOnlyDictionary<string, int> StageCounts(RawJson dashboard, Guid postingId);
}
