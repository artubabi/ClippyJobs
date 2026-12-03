using System.Text.Json.Nodes;
using ClippyJobs.McpServer.Domain.Api;
using ClippyJobs.McpServer.Domain.Pipeline;

namespace ClippyJobs.McpServer.Infrastructure.Json;

public sealed class JsonPipelineReader : IPipelineReader
{
    public PostingFacts PostingFacts(RawJson posting)
    {
        var node = JsonNode.Parse(posting.Text);
        return new PostingFacts(node?["title"]?.ToString(), node?["status"]?.ToString());
    }

    public IReadOnlyDictionary<string, int> StageCounts(RawJson dashboard, Guid postingId)
    {
        var row = (JsonNode.Parse(dashboard.Text)?["pipeline"] as JsonArray ?? [])
            .FirstOrDefault(item => Guid.TryParse(item?["jobPostingId"]?.GetValue<string>(), out var id) && id == postingId);
        return (row?["stages"] as JsonArray ?? [])
            .Where(item => item?["stage"] is not null)
            .ToDictionary(item => item!["stage"]!.GetValue<string>(), item => item!["count"]?.GetValue<int>() ?? 0, StringComparer.Ordinal);
    }
}
