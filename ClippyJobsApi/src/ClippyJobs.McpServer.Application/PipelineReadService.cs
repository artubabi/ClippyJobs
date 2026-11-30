using System.Text.Json.Nodes;
using ClippyJobs.McpServer.Domain;

namespace ClippyJobs.McpServer.Application;

public sealed class PipelineReadService(ApiReader api, ToolOutputFactory results)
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

        return results.Data(tool, new JsonObject
        {
            ["jobPostingId"] = postingId,
            ["title"] = posting.Body?["title"]?.DeepClone(),
            ["status"] = posting.Body?["status"]?.DeepClone(),
            ["total"] = counts.Values.Sum(),
            ["stages"] = stages,
        });
    }

    public Task<ToolOutput> ListApplicationsAsync(Guid postingId, ApplicationStage? stage, CancellationToken cancellationToken) =>
        api.GetAsync(
            "list_applications",
            stage is null ? $"job-postings/{postingId}/applications" : $"job-postings/{postingId}/applications?stage={stage}",
            cancellationToken,
            Projections.ApplicationLine.Apply);

    public Task<ToolOutput> GetApplicationAsync(Guid id, CancellationToken cancellationToken) =>
        api.GetAsync("get_application", $"applications/{id}", cancellationToken, Projections.ApplicationDetail.Apply);
}
