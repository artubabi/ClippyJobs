namespace ClippyJobs.McpServer.Domain;

public interface IPipelineReader
{
    PostingFacts PostingFacts(RawJson posting);

    IReadOnlyDictionary<string, int> StageCounts(RawJson dashboard, Guid postingId);
}
