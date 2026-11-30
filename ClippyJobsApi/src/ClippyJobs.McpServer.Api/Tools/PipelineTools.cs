using System.ComponentModel;
using ClippyJobs.McpServer.Application;
using ClippyJobs.McpServer.Domain;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ClippyJobs.McpServer.Api.Tools;

[McpServerToolType]
public static class PipelineTools
{
    [McpServerTool(Name = "pipeline_summary", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Counts the applications of one job posting per pipeline stage (New, Assessed, Shortlisted, Interviewed, Offer, Rejected), with the total, the posting's title and status.")]
    public static Task<CallToolResult> PipelineSummaryAsync(
        PipelineReadService pipeline,
        [Description("Id of the job posting (a GUID from list_postings).")] Guid postingId,
        CancellationToken cancellationToken) =>
        pipeline.SummaryAsync(postingId, cancellationToken).ToResult();

    [McpServerTool(Name = "list_applications", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Lists the applications of one job posting, newest first: id, reference number, CV name, stage, submission date, CV flags and the latest agent assessment (score, recommendation, needs human review). Optionally only one stage.")]
    public static Task<CallToolResult> ListApplicationsAsync(
        PipelineReadService pipeline,
        [Description("Id of the job posting (a GUID from list_postings).")] Guid postingId,
        [Description("Only applications in this pipeline stage. Leave empty for all stages.")] ApplicationStage? stage = null,
        CancellationToken cancellationToken = default) =>
        pipeline.ListApplicationsAsync(postingId, stage, cancellationToken).ToResult();

    [McpServerTool(Name = "get_application", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Reads one application: stage, CV flags, rejection reason, the latest agent assessment with its evidence per requirement, and the audit history (who changed what, when and why). The CV text and the PDF are never returned.")]
    public static Task<CallToolResult> GetApplicationAsync(
        PipelineReadService pipeline,
        [Description("Id of the application (a GUID from list_applications).")] Guid id,
        CancellationToken cancellationToken) =>
        pipeline.GetApplicationAsync(id, cancellationToken).ToResult();
}
