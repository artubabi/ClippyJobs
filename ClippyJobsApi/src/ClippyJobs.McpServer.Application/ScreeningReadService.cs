using ClippyJobs.McpServer.Domain.Api;
using ClippyJobs.McpServer.Domain.Tools;

namespace ClippyJobs.McpServer.Application;

public sealed class ScreeningReadService(IApiReader api, IResponseProjector projector, IToolResultWriter writer)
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

        var result = projector.RunOverview(run.Body!, applicationId);
        return result.Problem switch
        {
            RunOverviewProblem.UnexpectedShape => writer.Failure(tool, ToolError.UnexpectedShape),
            RunOverviewProblem.ApplicationNotInRun => writer.Failure(tool, ToolError.ApplicationNotInRun),
            _ => writer.Data(tool, result.Overview!),
        };
    }

    public Task<ToolOutput> GetBudgetStatusAsync(CancellationToken cancellationToken) =>
        api.GetAsync("get_budget_status", "dashboard", cancellationToken, projector.Budget);

    public Task<ToolOutput> GetAgentStatusAsync(CancellationToken cancellationToken) =>
        api.GetAsync("get_agent_status", "agent-status", cancellationToken);
}
