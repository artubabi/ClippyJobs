using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ClippyJobs.McpServer.Tools;

[McpServerToolType]
public static class ScreeningTools
{
    [McpServerTool(Name = "list_screening_runs", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Lists screening runs, newest first: id, status, requested, total and assessed counts, whether a shortlist proposal exists, turns, cost in USD and dates. With a posting id the whole history of that posting, without it the 20 latest runs of all postings (with their posting id).")]
    public static Task<CallToolResult> ListScreeningRunsAsync(
        ApiTool api,
        [Description("Id of a job posting to list only its runs. Leave empty for the latest runs of all postings.")] Guid? postingId = null,
        CancellationToken cancellationToken = default) =>
        api.GetAsync("list_screening_runs", postingId is null ? "screening-runs" : $"job-postings/{postingId}/screening-runs", cancellationToken);

    [McpServerTool(Name = "get_screening_run", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Reads one screening run: status, progress, limits, turns, cost, error, every assessment (score, recommendation, rationale, needs human review, CV flags, evidence per requirement with CV quotes) and the shortlist proposal with its decision.")]
    public static Task<CallToolResult> GetScreeningRunAsync(
        ApiTool api,
        [Description("Id of the screening run (a GUID from list_screening_runs).")] Guid id,
        CancellationToken cancellationToken) =>
        api.GetAsync("get_screening_run", $"screening-runs/{id}", cancellationToken);

    [McpServerTool(Name = "get_budget_status", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Today's screening budget (UTC day): spentUsd (what today's runs commit), dailyLimitUsd and runBudgetUsd (what a new run reserves). A new run fits while spentUsd + runBudgetUsd <= dailyLimitUsd. Fairness audits have their own budget and are not counted.")]
    public static Task<CallToolResult> GetBudgetStatusAsync(ApiTool api, CancellationToken cancellationToken) =>
        api.GetAsync("get_budget_status", "dashboard", cancellationToken, dashboard => dashboard?["budget"]?.DeepClone());

    [McpServerTool(Name = "get_agent_status", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Whether the screening agent can work: Ready, NotConfigured (the model key or the service key is missing, so runs are refused) or Unreachable (the agent container does not answer).")]
    public static Task<CallToolResult> GetAgentStatusAsync(ApiTool api, CancellationToken cancellationToken) =>
        api.GetAsync("get_agent_status", "agent-status", cancellationToken);
}
