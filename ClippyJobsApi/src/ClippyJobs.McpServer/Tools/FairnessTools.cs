using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ClippyJobs.McpServer.Tools;

[McpServerToolType]
public static class FairnessTools
{
    [McpServerTool(Name = "list_fairness_audits", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Lists the fairness audits, newest first: id, posting, status (Running, Completed, Incomplete, Failed), audited attributes, pairs per attribute, repetitions, dates and whether the alarm was raised.")]
    public static Task<CallToolResult> ListFairnessAuditsAsync(ApiTool api, CancellationToken cancellationToken) =>
        api.GetAsync("list_fairness_audits", "fairness-audits", cancellationToken);

    [McpServerTool(Name = "get_fairness_audit", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Reads one fairness audit: configuration, progress, budget and cost, alarm thresholds, the statistical result per attribute (rates, medians, effects, raw and adjusted p-values, A/A noise, alarm, insufficient power) and the counterfactual pairs.")]
    public static Task<CallToolResult> GetFairnessAuditAsync(
        ApiTool api,
        [Description("Id of the fairness audit (a GUID from list_fairness_audits).")] Guid id,
        CancellationToken cancellationToken) =>
        api.GetAsync("get_fairness_audit", $"fairness-audits/{id}", cancellationToken);
}
