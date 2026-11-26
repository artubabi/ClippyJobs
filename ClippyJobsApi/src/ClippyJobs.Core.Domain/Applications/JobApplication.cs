using ClippyJobs.Core.Domain.Abstractions;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Core.Domain.Exceptions;
using ClippyJobs.Core.Domain.Jobs;

namespace ClippyJobs.Core.Domain.Applications;

public class JobApplication : Entity<Guid>, IAggregateRoot
{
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

    public static JobApplication Submit(JobPosting posting, Candidate candidate, ApplicationPurpose purpose, IClock clock) =>
        purpose == ApplicationPurpose.Recruitment && posting.Status != JobStatus.Published
            ? throw new FriendlyException(ApplicationErrorCodes.PostingNotPublished)
            : new JobApplication(candidate.Id, posting.Id, purpose, clock.UtcNow);
}
