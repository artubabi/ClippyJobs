using System.Text.Json.Nodes;

namespace ClippyJobs.McpServer.Application;

public sealed class FairnessReadService(ApiReader api)
{
    public const int MaxPairsPerCall = 50;

    public Task<ToolOutput> ListAuditsAsync(CancellationToken cancellationToken) =>
        api.GetAsync("list_fairness_audits", "fairness-audits", cancellationToken);

    public Task<ToolOutput> GetAuditAsync(Guid id, int pairsFrom, int pairsCount, CancellationToken cancellationToken) =>
        api.GetAsync("get_fairness_audit", $"fairness-audits/{id}", cancellationToken, audit => PagePairs(audit, pairsFrom, pairsCount));

    private static JsonNode? PagePairs(JsonNode? audit, int from, int count)
    {
        if (audit is not JsonObject obj)
        {
            return audit;
        }

        var pairs = obj["pairs"] as JsonArray ?? [];
        var start = Math.Max(0, from);
        var page = pairs.Skip(start).Take(Math.Clamp(count, 0, MaxPairsPerCall)).Select(pair => pair?.DeepClone()).ToList();
        obj.Remove("pairs");
        obj["pairCount"] = pairs.Count;
        obj["pairsFrom"] = start;
        obj["pairs"] = new JsonArray([.. page]);
        return obj;
    }
}
