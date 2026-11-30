using System.ComponentModel;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ClippyJobs.McpServer.Tools;

[McpServerToolType]
public static class PipelineTools
{
    [McpServerTool(Name = "pipeline_summary", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Counts the applications of one job posting per pipeline stage (New, Assessed, Shortlisted, Interviewed, Offer, Rejected), with the total, the posting's title and status.")]
    public static async Task<CallToolResult> PipelineSummaryAsync(
        ApiTool api,
        [Description("Id of the job posting (a GUID from list_postings).")] Guid postingId,
        CancellationToken cancellationToken)
    {
        const string tool = "pipeline_summary";
        var posting = await api.ReadAsync(tool, $"job-postings/{postingId}", cancellationToken);
        if (posting.Error is not null)
        {
            return posting.Error;
        }

        // The dashboard already counts per posting, so no application list is downloaded. A draft has no row there and no applications.
        var dashboard = await api.ReadAsync(tool, "dashboard", cancellationToken);
        if (dashboard.Error is not null)
        {
            return dashboard.Error;
        }

        var row = (dashboard.Body?["pipeline"] as JsonArray ?? [])
            .FirstOrDefault(item => Guid.TryParse(item?["jobPostingId"]?.GetValue<string>(), out var id) && id == postingId);
        var counts = (row?["stages"] as JsonArray ?? [])
            .Where(item => item?["stage"] is not null)
            .ToDictionary(item => item!["stage"]!.GetValue<string>(), item => item!["count"]?.GetValue<int>() ?? 0, StringComparer.Ordinal);

        var stages = new JsonObject();
        foreach (var stage in Enum.GetNames<ApplicationStage>())
        {
            stages[stage] = counts.GetValueOrDefault(stage);
        }

        return api.Results.Data(tool, new JsonObject
        {
            ["jobPostingId"] = postingId,
            ["title"] = posting.Body?["title"]?.DeepClone(),
            ["status"] = posting.Body?["status"]?.DeepClone(),
            ["total"] = counts.Values.Sum(),
            ["stages"] = stages,
        });
    }

    [McpServerTool(Name = "list_applications", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Lists the applications of one job posting, newest first: id, reference number, CV name, stage, submission date, CV flags and the latest agent assessment (score, recommendation, needs human review). Optionally only one stage.")]
    public static Task<CallToolResult> ListApplicationsAsync(
        ApiTool api,
        [Description("Id of the job posting (a GUID from list_postings).")] Guid postingId,
        [Description("Only applications in this pipeline stage. Leave empty for all stages.")] ApplicationStage? stage = null,
        CancellationToken cancellationToken = default) =>
        api.GetAsync(
            "list_applications",
            stage is null ? $"job-postings/{postingId}/applications" : $"job-postings/{postingId}/applications?stage={stage}",
            cancellationToken,
            Projections.ApplicationLine.Apply);

    [McpServerTool(Name = "get_application", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Reads one application: stage, CV flags, rejection reason, the latest agent assessment with its evidence per requirement, and the audit history (who changed what, when and why). The CV text and the PDF are never returned.")]
    public static Task<CallToolResult> GetApplicationAsync(
        ApiTool api,
        [Description("Id of the application (a GUID from list_applications).")] Guid id,
        CancellationToken cancellationToken) =>
        api.GetAsync("get_application", $"applications/{id}", cancellationToken, Projections.ApplicationDetail.Apply);
}
