using System.Text.Json.Nodes;
using ClippyJobs.McpServer.Domain;

namespace ClippyJobs.McpServer.Application;

public sealed class ScreeningReadService(ApiReader api, ToolOutputFactory results)
{
    public Task<ToolOutput> ListRunsAsync(Guid? postingId, CancellationToken cancellationToken) =>
        api.GetAsync("list_screening_runs", postingId is null ? "screening-runs" : $"job-postings/{postingId}/screening-runs", cancellationToken);

    public async Task<ToolOutput> GetRunAsync(Guid id, Guid? applicationId, CancellationToken cancellationToken)
    {
        const string tool = "get_screening_run";
        var run = await api.ReadAsync(tool, $"screening-runs/{id}", cancellationToken);
        if (run.Error is not null)
        {
            return run.Error;
        }

        if (Projections.RunOverview.Apply(run.Body) is not JsonObject overview)
        {
            return ToolOutputFactory.Error(tool, "upstream_rejected", "The API answered with an unexpected shape.");
        }

        if (applicationId is null)
        {
            return results.Data(tool, overview);
        }

        var assessment = OfApplication(run.Body?["assessments"], applicationId.Value);
        var item = OfApplication(run.Body?["proposal"]?["items"], applicationId.Value);
        if (assessment is null && item is null)
        {
            return ToolOutputFactory.Error(tool, "screening.application_not_found", "This application has no assessment and no proposal item in this run.", 404);
        }

        overview["application"] = new JsonObject
        {
            ["assessment"] = Projections.AssessmentDetail.Apply(assessment),
            ["proposalItem"] = Projections.ShortlistItemDetail.Apply(item),
        };
        return results.Data(tool, overview);
    }

    public Task<ToolOutput> GetBudgetStatusAsync(CancellationToken cancellationToken) =>
        api.GetAsync("get_budget_status", "dashboard", cancellationToken, dashboard => dashboard?["budget"]?.DeepClone());

    public Task<ToolOutput> GetAgentStatusAsync(CancellationToken cancellationToken) =>
        api.GetAsync("get_agent_status", "agent-status", cancellationToken);

    private static JsonNode? OfApplication(JsonNode? list, Guid applicationId) =>
        (list as JsonArray ?? []).FirstOrDefault(entry => Guid.TryParse(entry?["applicationId"]?.GetValue<string>(), out var value) && value == applicationId);
}
