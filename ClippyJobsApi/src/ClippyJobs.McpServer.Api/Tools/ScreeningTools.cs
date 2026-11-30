using System.ComponentModel;
using System.Text.Json.Nodes;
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
    [Description("Reads one screening run: status, progress, limits, turns, cost, error, one line per assessment (application, score, recommendation, needs human review, CV flags) and the shortlist proposal with its ranked candidates and decision. With an application id it adds that application's full assessment (rationale and evidence per requirement with CV quotes) and its proposal justification.")]
    public static async Task<CallToolResult> GetScreeningRunAsync(
        ApiTool api,
        [Description("Id of the screening run (a GUID from list_screening_runs).")] Guid id,
        [Description("Optional id of an application assessed in this run, to read its rationale, evidence and proposal justification.")] Guid? applicationId = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "get_screening_run";
        var run = await api.ReadAsync(tool, $"screening-runs/{id}", cancellationToken);
        if (run.Error is not null)
        {
            return run.Error;
        }

        if (Projections.RunOverview.Apply(run.Body) is not JsonObject overview)
        {
            return api.Results.Error(tool, "upstream_rejected", "The API answered with an unexpected shape.");
        }

        if (applicationId is null)
        {
            return api.Results.Data(tool, overview);
        }

        var assessment = OfApplication(run.Body?["assessments"], applicationId.Value);
        var item = OfApplication(run.Body?["proposal"]?["items"], applicationId.Value);
        if (assessment is null && item is null)
        {
            return api.Results.Error(tool, "screening.application_not_found", "This application has no assessment and no proposal item in this run.", 404);
        }

        overview["application"] = new JsonObject
        {
            ["assessment"] = Projections.AssessmentDetail.Apply(assessment),
            ["proposalItem"] = Projections.ShortlistItemDetail.Apply(item),
        };
        return api.Results.Data(tool, overview);
    }

    private static JsonNode? OfApplication(JsonNode? list, Guid applicationId) =>
        (list as JsonArray ?? []).FirstOrDefault(entry => Guid.TryParse(entry?["applicationId"]?.GetValue<string>(), out var value) && value == applicationId);

    [McpServerTool(Name = "get_budget_status", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Today's screening budget (UTC day): spentUsd (what today's runs commit), dailyLimitUsd and runBudgetUsd (what a new run reserves). A new run fits while spentUsd + runBudgetUsd <= dailyLimitUsd. Fairness audits have their own budget and are not counted.")]
    public static Task<CallToolResult> GetBudgetStatusAsync(ApiTool api, CancellationToken cancellationToken) =>
        api.GetAsync("get_budget_status", "dashboard", cancellationToken, dashboard => dashboard?["budget"]?.DeepClone());

    [McpServerTool(Name = "get_agent_status", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Whether the screening agent can work: Ready, NotConfigured (the model key or the service key is missing, so runs are refused) or Unreachable (the agent container does not answer).")]
    public static Task<CallToolResult> GetAgentStatusAsync(ApiTool api, CancellationToken cancellationToken) =>
        api.GetAsync("get_agent_status", "agent-status", cancellationToken);
}
