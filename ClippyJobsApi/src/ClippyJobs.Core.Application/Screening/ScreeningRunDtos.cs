using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Application.Screening;

public sealed record StartScreeningRequest(int Count);

public sealed record ScreeningRunStartedDto(Guid RunId);

public sealed record EligibleCountDto(int Count, int MaxPerRun);

public sealed record ScreeningRunSummaryDto(
    Guid Id,
    ScreeningRunStatus Status,
    int RequestedCount,
    int TotalCount,
    int AssessedCount,
    bool HasProposal,
    int Turns,
    decimal CostUsd,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt);

public sealed record RecentScreeningRunDto(
    Guid Id,
    Guid JobPostingId,
    ScreeningRunStatus Status,
    int RequestedCount,
    int TotalCount,
    int AssessedCount,
    bool HasProposal,
    int Turns,
    decimal CostUsd,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt);

public sealed record EvidenceDto(Guid RequirementId, string RequirementDescription, RequirementKind? RequirementKind, EvidenceLevel Level, string CvQuote);

public sealed record AssessmentDto(
    Guid ScreeningRunId,
    Guid ApplicationId,
    string ReferenceNumber,
    string CvName,
    int Score,
    Recommendation Recommendation,
    string Rationale,
    bool RequiresHumanReview,
    IReadOnlyList<string> Flags,
    IReadOnlyList<EvidenceDto> Evidence);

public sealed record ShortlistItemDto(Guid ApplicationId, string ReferenceNumber, string CvName, int Rank, string Justification);

public sealed record ShortlistProposalDto(
    Guid Id,
    Guid RunId,
    ShortlistProposalStatus Status,
    string Summary,
    bool? WasModified,
    string? DecisionReason,
    DateTimeOffset? DecidedAt,
    IReadOnlyList<ShortlistItemDto> Items);

public sealed record AcceptShortlistRequest(IReadOnlyList<Guid>? ApplicationIds);

public sealed record DismissShortlistRequest(string? Reason);

public sealed record ScreeningRunDto(
    Guid Id,
    Guid JobPostingId,
    ScreeningRunStatus Status,
    int RequestedCount,
    int TotalCount,
    int AssessedCount,
    int MaxTurns,
    decimal MaxBudgetUsd,
    int Turns,
    decimal CostUsd,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    string? Error,
    IReadOnlyList<AssessmentDto> Assessments,
    ShortlistProposalDto? Proposal);
