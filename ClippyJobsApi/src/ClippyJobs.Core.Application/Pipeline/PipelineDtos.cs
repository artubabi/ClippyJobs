using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Auditing;

namespace ClippyJobs.Core.Application.Pipeline;

public sealed record PipelineItemDto(
    Guid Id,
    string ReferenceNumber,
    string CvName,
    PipelineStage Stage,
    DateTimeOffset SubmittedAt,
    IReadOnlyList<string> Flags);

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
    IReadOnlyList<AuditEntryDto> History);

public sealed record MoveRequest(PipelineStage Stage);

public sealed record RejectRequest(string? Reason);
