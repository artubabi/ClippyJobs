using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Domain.Dashboard;

/// <param name="StageCounts">Recruitment applications per stage. Stages without applications are missing.</param>
/// <param name="AwaitingScreening">Recruitment applications in stage <c>New</c> that are not part of a <c>Pending</c> or <c>Running</c> run.</param>
public sealed record PostingOverview(Guid JobPostingId, string Title, JobStatus Status, DateTimeOffset CreatedAt, IReadOnlyDictionary<PipelineStage, int> StageCounts, int AwaitingScreening);

public sealed record RunOverview(Guid RunId, Guid JobPostingId, ScreeningRunStatus Status, int AssessedCount, int TotalCount, decimal CostUsd, DateTimeOffset CreatedAt, DateTimeOffset? FinishedAt);

public sealed record PendingProposalOverview(Guid ProposalId, Guid RunId, Guid JobPostingId, int ProposedCount, DateTimeOffset? RunFinishedAt);

public sealed record AuditOverview(Guid AuditId, Guid JobPostingId, FairnessAuditStatus Status, DateTimeOffset CreatedAt, DateTimeOffset? FinishedAt, bool HasAlarm);

/// <summary>Counts and short lists for the recruiter dashboard. Only <c>Recruitment</c> applications and runs are visible, and nothing personal.</summary>
public interface IDashboardReader
{
    Task<IReadOnlyList<PostingOverview>> ListPostingsAsync(CancellationToken cancellationToken);

    /// <summary>The newest runs first.</summary>
    Task<IReadOnlyList<RunOverview>> ListRecentRunsAsync(int count, CancellationToken cancellationToken);

    /// <summary>Runs that ended <c>Failed</c>, <c>TimedOut</c> or <c>LimitExceeded</c> at or after the given moment, the latest first.</summary>
    Task<IReadOnlyList<RunOverview>> ListStoppedRunsAsync(DateTimeOffset finishedSince, int count, CancellationToken cancellationToken);

    /// <summary>Proposals in <c>PendingReview</c> whose run is final, so the recruiter can decide; the latest first.</summary>
    Task<IReadOnlyList<PendingProposalOverview>> ListPendingProposalsAsync(int count, CancellationToken cancellationToken);

    Task<AuditOverview?> GetLatestAuditAsync(CancellationToken cancellationToken);
}
