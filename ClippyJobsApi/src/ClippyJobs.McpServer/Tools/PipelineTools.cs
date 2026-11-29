using System.ComponentModel;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ClippyJobs.McpServer.Tools;

[McpServerToolType]
public static class PipelineTools
{
    [McpServerTool(Name = "pipeline_summary", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Counts the applications of one job posting per pipeline stage (New, Assessed, Shortlisted, Interviewed, Offer, Rejected), with the total.")]
    public static Task<CallToolResult> PipelineSummaryAsync(
        ApiTool api,
        [Description("Id of the job posting (a GUID from list_postings).")] Guid postingId,
        CancellationToken cancellationToken) =>
        api.GetAsync("pipeline_summary", $"job-postings/{postingId}/applications", cancellationToken, applications => Summary(postingId, applications));

    [McpServerTool(Name = "list_applications", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Lists the applications of one job posting, newest first: id, reference number, CV name, stage, submission date, CV flags and the latest agent assessment (score, recommendation, needs human review). Optionally only one stage.")]
    public static Task<CallToolResult> ListApplicationsAsync(
        ApiTool api,
        [Description("Id of the job posting (a GUID from list_postings).")] Guid postingId,
        [Description("Only applications in this pipeline stage. Leave empty for all stages.")] ApplicationStage? stage = null,
        CancellationToken cancellationToken = default) =>
        api.GetAsync("list_applications", stage is null ? $"job-postings/{postingId}/applications" : $"job-postings/{postingId}/applications?stage={stage}", cancellationToken);

    [McpServerTool(Name = "get_application", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Reads one application: stage, CV flags, rejection reason, the latest agent assessment with its evidence per requirement, and the audit history (who changed what, when and why). The CV text and the PDF are never returned.")]
    public static Task<CallToolResult> GetApplicationAsync(
        ApiTool api,
        [Description("Id of the application (a GUID from list_applications).")] Guid id,
        CancellationToken cancellationToken) =>
        api.GetAsync("get_application", $"applications/{id}", cancellationToken);

    private static JsonObject Summary(Guid postingId, JsonNode? applications)
    {
        var stages = (applications as JsonArray ?? [])
            .Select(application => application?["stage"]?.GetValue<string>())
            .ToList();

        var counts = new JsonObject();
        foreach (var stage in Enum.GetNames<ApplicationStage>())
        {
            counts[stage] = stages.Count(value => value == stage);
        }

        return new JsonObject { ["jobPostingId"] = postingId, ["total"] = stages.Count, ["stages"] = counts };
    }
}
