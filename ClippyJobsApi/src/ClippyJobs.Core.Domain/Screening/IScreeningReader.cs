using ClippyJobs.Core.Domain.Candidates;

namespace ClippyJobs.Core.Domain.Screening;

public sealed record ScreeningRunSummary(
    Guid RunId,
    Guid JobPostingId,
    ScreeningMode Mode,
    ScreeningRunStatus Status,
    int RequestedCount,
    int TotalCount,
    int AssessedCount,
    bool HasProposal,
    int Turns,
    decimal CostUsd,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt);

public sealed record ScreeningApplicationInfo(Guid ApplicationId, string ReferenceNumber, string CvName, CvFlags Flags);

/// <summary>Read models for the recruiter's screening pages. Only <c>Recruitment</c> applications and runs are visible.</summary>
public interface IScreeningReader
{
    Task<IReadOnlyList<ScreeningRunSummary>> ListRunsByPostingAsync(Guid jobPostingId, CancellationToken cancellationToken);

    /// <summary>The newest runs of all postings first.</summary>
    Task<IReadOnlyList<ScreeningRunSummary>> ListRecentRunsAsync(int count, CancellationToken cancellationToken);

    Task<IReadOnlyList<ScreeningApplicationInfo>> GetApplicationInfoAsync(IReadOnlyCollection<Guid> applicationIds, CancellationToken cancellationToken);
}
