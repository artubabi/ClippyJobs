namespace ClippyJobs.McpServer.Domain.Pipeline;

public sealed record PostingFacts(string? Title, string? Status);

/// <summary>The applications of one posting counted per pipeline stage: all six stages in pipeline order, a stage without applications counts zero.</summary>
public sealed record PipelineSummary(Guid JobPostingId, string? Title, string? Status, int Total, IReadOnlyDictionary<string, int> Stages)
{
    public static PipelineSummary Of(Guid postingId, PostingFacts posting, IReadOnlyDictionary<string, int> counts)
    {
        var stages = new Dictionary<string, int>();
        foreach (var stage in Enum.GetNames<ApplicationStage>())
        {
            stages[stage] = counts.GetValueOrDefault(stage);
        }

        return new PipelineSummary(postingId, posting.Title, posting.Status, counts.Values.Sum(), stages);
    }
}
