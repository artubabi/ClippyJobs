using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Domain.Applications;

public sealed record PipelineItem(
    Guid ApplicationId,
    string ReferenceNumber,
    string CvName,
    PipelineStage Stage,
    DateTimeOffset SubmittedAt,
    CvFlags Flags,
    AssessmentSummary? LatestAssessment = null)
{
    public bool HasAssessment => LatestAssessment is not null;
}

public sealed record PipelineDetail(
    Guid ApplicationId,
    Guid JobPostingId,
    string ReferenceNumber,
    string CvName,
    PipelineStage Stage,
    DateTimeOffset SubmittedAt,
    CvFlags Flags,
    string SanitizedText,
    string? RejectionReason);

public sealed record CvFile(string CvName, byte[] Pdf);
