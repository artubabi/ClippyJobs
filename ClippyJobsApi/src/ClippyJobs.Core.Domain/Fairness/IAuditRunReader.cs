using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Domain.Fairness;

/// <summary>One single-assessment run of the audit with its assessment, if the agent has submitted one.</summary>
public sealed record AuditRunState(Guid RunId, Guid ApplicationId, ScreeningRunStatus Status, decimal CostUsd, decimal MaxBudgetUsd, int? Score, Recommendation? Recommendation)
{
    public bool IsFinished => Status is not (ScreeningRunStatus.Pending or ScreeningRunStatus.Running);
}

public sealed record AuditAssessment(Guid ApplicationId, int Score, Recommendation Recommendation);

/// <summary>Reads the progress of the audit's assessment runs. Fresh data on every call, so the audit can poll while the agent works in another process.</summary>
public interface IAuditRunReader
{
    Task<IReadOnlyList<AuditRunState>> GetStatesAsync(IReadOnlyCollection<Guid> runIds, CancellationToken cancellationToken);

    /// <summary>The assessments of the given audit applications from their finished audit runs, to conclude an audit that was interrupted.</summary>
    Task<IReadOnlyList<AuditAssessment>> GetAssessmentsAsync(IReadOnlyCollection<Guid> applicationIds, CancellationToken cancellationToken);
}
