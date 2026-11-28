using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Jobs;

namespace ClippyJobs.Core.Application.Applications;

public class ApplicationSubmissionService(
    ICandidateRepository candidates,
    IJobPostingRepository postings,
    IApplicationRepository applications,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public async Task<ApplicationSubmissionResult> ApplyAsync(Guid postingId, string? cvName, ApplicationPurpose purpose, CancellationToken cancellationToken)
    {
        var application = await SubmitAsync(postingId, cvName, purpose, cancellationToken);
        return new ApplicationSubmissionResult(application.ReferenceNumber.Value);
    }

    /// <summary>Submits the application and returns it, for callers that need its id (the fairness audit). The public API only returns the reference number.</summary>
    public async Task<JobApplication> SubmitAsync(Guid postingId, string? cvName, ApplicationPurpose purpose, CancellationToken cancellationToken)
    {
        var name = CvName.Create(cvName ?? string.Empty);

        var posting = await postings.GetByIdAsync(postingId, cancellationToken);
        if (posting is null || (purpose == ApplicationPurpose.Recruitment && posting.Status != JobStatus.Published))
        {
            throw new NotFoundException(JobPostingErrorCodes.NotFound);
        }

        var candidate = await candidates.GetByCvNameAsync(name, cancellationToken)
            ?? throw new NotFoundException(ApplicationErrorCodes.CvNotFound);

        // Audit CVs exist only for the fairness audit, a visitor must not be able to use them (arc42 8.10).
        if (candidate.IsAuditOnly && purpose == ApplicationPurpose.Recruitment)
        {
            throw new NotFoundException(ApplicationErrorCodes.CvNotFound);
        }

        if (await applications.ExistsActiveAsync(candidate.Id, posting.Id, cancellationToken))
        {
            throw new ConflictException(ApplicationErrorCodes.AlreadySubmitted);
        }

        var application = JobApplication.Submit(posting, candidate, purpose, clock);
        await applications.AddAsync(application, cancellationToken);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException exception) when (exception.ConstraintName.Contains("Candidate_Posting", StringComparison.Ordinal))
        {
            throw new ConflictException(ApplicationErrorCodes.AlreadySubmitted);
        }

        return application;
    }
}
