using ClippyJobs.McpServer.Domain.Api;
using ClippyJobs.McpServer.Domain.Fairness;
namespace ClippyJobs.McpServer.Domain.Tools;

public enum Projection
{
    ApplicationLine,
    ApplicationDetail,
}

public enum RunOverviewProblem
{
    None,
    UnexpectedShape,
    ApplicationNotInRun,
}

public sealed record RunOverviewResult(RawJson? Overview, RunOverviewProblem Problem);

/// <summary>Shapes the API's answers before they leave the server: allow-lists for CV-bearing DTOs, removal of the fields no tool may return, and the pages and blocks some tools return.</summary>
public interface IResponseProjector
{
    RawJson RemoveForbiddenFields(RawJson body);

    RawJson Project(RawJson body, Projection projection);

    RunOverviewResult RunOverview(RawJson run, Guid? applicationId);

    RawJson Budget(RawJson dashboard);

    RawJson PagePairs(RawJson audit, PairPage page);
}
