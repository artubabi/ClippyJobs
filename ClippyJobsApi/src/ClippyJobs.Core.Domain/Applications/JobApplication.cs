using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Jobs;

namespace ClippyJobs.Core.Domain.Applications;

public class JobApplication : Entity<Guid>, IAggregateRoot, IHasAuditReason
{
    public const int MaxReasonLength = 1000;

    private static readonly Dictionary<PipelineStage, PipelineStage[]> RecruiterTransitions = new Dictionary<PipelineStage, PipelineStage[]>
    {
        [PipelineStage.New] = [PipelineStage.Shortlisted, PipelineStage.Rejected],
        [PipelineStage.Assessed] = [PipelineStage.Shortlisted, PipelineStage.Rejected],
        [PipelineStage.Shortlisted] = [PipelineStage.Interviewed, PipelineStage.Rejected, PipelineStage.Assessed, PipelineStage.New],
        [PipelineStage.Interviewed] = [PipelineStage.Offer, PipelineStage.Rejected],
    };

    private string? _auditReason;

    private JobApplication()
        : base(Guid.Empty)
    {
        ReferenceNumber = ReferenceNumber.Parse("0000000000");
    }

    private JobApplication(Guid candidateId, Guid jobPostingId, ApplicationPurpose purpose, DateTimeOffset submittedAt)
        : base(Guid.NewGuid())
    {
        CandidateId = candidateId;
        JobPostingId = jobPostingId;
        Purpose = purpose;
        Stage = PipelineStage.New;
        SubmittedAt = submittedAt;
        ReferenceNumber = ReferenceNumber.Generate();
    }

    public Guid CandidateId { get; private set; }

    public Guid JobPostingId { get; private set; }

    public ApplicationPurpose Purpose { get; private set; }

    public PipelineStage Stage { get; private set; }

    public DateTimeOffset SubmittedAt { get; private set; }

    public ReferenceNumber ReferenceNumber { get; private set; }

    public string? RejectionReason { get; private set; }

    string? IHasAuditReason.AuditReason => _auditReason;

    public static JobApplication Submit(JobPosting posting, Candidate candidate, ApplicationPurpose purpose, IClock clock) =>
        purpose == ApplicationPurpose.Recruitment && posting.Status != JobStatus.Published
            ? throw new FriendlyException(ApplicationErrorCodes.PostingNotPublished)
            : new JobApplication(candidate.Id, posting.Id, purpose, clock.UtcNow);

    public void MarkAssessed()
    {
        if (Stage == PipelineStage.New)
        {
            Stage = PipelineStage.Assessed;
            _auditReason = null;
        }
    }

    public void Shortlist(Actor actor)
    {
        RequireRecruiter(actor);
        ChangeStage(PipelineStage.Shortlisted);
    }

    public void MoveTo(PipelineStage stage, Actor actor)
    {
        RequireRecruiter(actor);
        if (stage is not (PipelineStage.Interviewed or PipelineStage.Offer))
        {
            throw new ConflictException(PipelineErrorCodes.TransitionNotAllowed);
        }

        ChangeStage(stage);
    }

    public void Reject(Actor actor, string reason)
    {
        RequireRecruiter(actor);
        var trimmed = reason.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new FriendlyException(PipelineErrorCodes.ReasonRequired);
        }

        if (trimmed.Length > MaxReasonLength)
        {
            throw new FriendlyException(PipelineErrorCodes.ReasonTooLong);
        }

        ChangeStage(PipelineStage.Rejected);
        RejectionReason = trimmed;
        _auditReason = trimmed;
    }

    public void Unshortlist(Actor actor, bool hasAssessment, string? reason)
    {
        RequireRecruiter(actor);
        var trimmed = reason?.Trim();
        if (trimmed?.Length > MaxReasonLength)
        {
            throw new FriendlyException(PipelineErrorCodes.ReasonTooLong);
        }

        ChangeStage(hasAssessment ? PipelineStage.Assessed : PipelineStage.New);
        _auditReason = string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static void RequireRecruiter(Actor actor)
    {
        if (actor != Actor.Recruiter)
        {
            throw new FriendlyException(PipelineErrorCodes.RecruiterOnly, 403);
        }
    }

    private void ChangeStage(PipelineStage target)
    {
        if (!RecruiterTransitions.TryGetValue(Stage, out var allowed) || !allowed.Contains(target))
        {
            throw new ConflictException(PipelineErrorCodes.TransitionNotAllowed);
        }

        Stage = target;
        _auditReason = null;
    }
}
