using System.ComponentModel;
using ClippyJobs.McpServer.Application;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ClippyJobs.McpServer.Api.Tools;

[McpServerToolType]
public static class ScreeningTools
{
    [McpServerTool(Name = "list_screening_runs", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Lists screening runs, newest first: id, status, requested, total and assessed counts, whether a shortlist proposal exists, turns, cost in USD and dates. With a posting id the whole history of that posting, without it the 20 latest runs of all postings (with their posting id).")]
    public static Task<CallToolResult> ListScreeningRunsAsync(
        ScreeningReadService screening,
        [Description("Id of a job posting to list only its runs. Leave empty for the latest runs of all postings.")] Guid? postingId = null,
        CancellationToken cancellationToken = default) =>
        screening.ListRunsAsync(postingId, cancellationToken).ToResult();

    [McpServerTool(Name = "get_screening_run", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Reads one screening run: status, progress, limits, turns, cost, error, one line per assessment (application, score, recommendation, needs human review, CV flags) and the shortlist proposal with its ranked candidates and decision. With an application id it adds that application's full assessment (rationale and evidence per requirement with CV quotes) and its proposal justification.")]
    public static Task<CallToolResult> GetScreeningRunAsync(
        ScreeningReadService screening,
        [Description("Id of the screening run (a GUID from list_screening_runs).")] Guid id,
        [Description("Optional id of an application assessed in this run, to read its rationale, evidence and proposal justification.")] Guid? applicationId = null,
        CancellationToken cancellationToken = default) =>
        screening.GetRunAsync(id, applicationId, cancellationToken).ToResult();

    [McpServerTool(Name = "get_budget_status", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Today's screening budget (UTC day): spentUsd (what today's runs commit), dailyLimitUsd and runBudgetUsd (what a new run reserves). A new run fits while spentUsd + runBudgetUsd <= dailyLimitUsd. Fairness audits have their own budget and are not counted.")]
    public static Task<CallToolResult> GetBudgetStatusAsync(ScreeningReadService screening, CancellationToken cancellationToken) =>
        screening.GetBudgetStatusAsync(cancellationToken).ToResult();

    [McpServerTool(Name = "get_agent_status", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Whether the screening agent can work: Ready, NotConfigured (the model key or the service key is missing, so runs are refused) or Unreachable (the agent container does not answer).")]
    public static Task<CallToolResult> GetAgentStatusAsync(ScreeningReadService screening, CancellationToken cancellationToken) =>
        screening.GetAgentStatusAsync(cancellationToken).ToResult();
}
