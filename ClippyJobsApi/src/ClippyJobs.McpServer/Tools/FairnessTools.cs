using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ClippyJobs.McpServer.Tools;

[McpServerToolType]
public static class FairnessTools
{
    public const int MaxPairsPerCall = 50;

    [McpServerTool(Name = "list_fairness_audits", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Lists the fairness audits, newest first: id, posting, status (Running, Completed, Incomplete, Failed), audited attributes, pairs per attribute, repetitions, dates and whether the alarm was raised.")]
    public static Task<CallToolResult> ListFairnessAuditsAsync(ApiTool api, CancellationToken cancellationToken) =>
        api.GetAsync("list_fairness_audits", "fairness-audits", cancellationToken);

    [McpServerTool(Name = "get_fairness_audit", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Reads one fairness audit: configuration, progress, budget and cost, alarm thresholds, the statistical result per attribute (rates, medians, effects, raw and adjusted p-values, A/A noise, alarm, insufficient power) and the number of counterfactual pairs. The pairs themselves come in pages: set pairsCount (at most 50) and pairsFrom.")]
    public static Task<CallToolResult> GetFairnessAuditAsync(
        ApiTool api,
        [Description("Id of the fairness audit (a GUID from list_fairness_audits).")] Guid id,
        [Description("Position of the first pair to return, from 0, in creation order.")][Range(0, 100_000)] int pairsFrom = 0,
        [Description("How many pairs to return, 0 to 50. Default 0: results only.")][Range(0, MaxPairsPerCall)] int pairsCount = 0,
        CancellationToken cancellationToken = default) =>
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
