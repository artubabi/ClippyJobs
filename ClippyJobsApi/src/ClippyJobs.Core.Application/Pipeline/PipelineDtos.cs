using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Application.Pipeline;

public sealed record PipelineItemDto(
    Guid Id,
    string ReferenceNumber,
    string CvName,
    PipelineStage Stage,
    DateTimeOffset SubmittedAt,
    IReadOnlyList<string> Flags,
    AssessmentSummary? LatestAssessment,
    bool HasAssessment);

public sealed record AuditEntryDto(Actor Actor, string Action, string? Reason, DateTimeOffset OccurredAt);

public sealed record ApplicationDetailDto(
    Guid Id,
    Guid JobPostingId,
    string ReferenceNumber,
    string CvName,
    PipelineStage Stage,
    DateTimeOffset SubmittedAt,
    IReadOnlyList<string> Flags,
    string SanitizedText,
    string? RejectionReason,
    IReadOnlyList<AuditEntryDto> History,
    AssessmentDto? Assessment,
    bool HasAssessment);

public sealed record MoveRequest(PipelineStage Stage);

public sealed record RejectRequest(string? Reason);

public sealed record UnshortlistRequest(string? Reason);
