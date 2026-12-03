using ClippyJobs.McpServer.Domain.Api;
using ClippyJobs.McpServer.Domain.Pipeline;
using ClippyJobs.McpServer.Domain.Tools;

namespace ClippyJobs.McpServer.Application;

public sealed class PipelineReadService(IApiReader api, IPipelineReader pipeline, IResponseProjector projector, IToolResultWriter writer)
{
    public async Task<ToolOutput> SummaryAsync(Guid postingId, CancellationToken cancellationToken)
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

        var summary = PipelineSummary.Of(postingId, pipeline.PostingFacts(posting.Body!), pipeline.StageCounts(dashboard.Body!, postingId));
        return writer.Data(tool, summary);
    }

    public Task<ToolOutput> ListApplicationsAsync(Guid postingId, ApplicationStage? stage, CancellationToken cancellationToken) =>
        api.GetAsync(
            "list_applications",
            stage is null ? $"job-postings/{postingId}/applications" : $"job-postings/{postingId}/applications?stage={stage}",
            cancellationToken,
            body => projector.Project(body, Projection.ApplicationLine));

    public Task<ToolOutput> GetApplicationAsync(Guid id, CancellationToken cancellationToken) =>
        api.GetAsync("get_application", $"applications/{id}", cancellationToken, body => projector.Project(body, Projection.ApplicationDetail));
}
