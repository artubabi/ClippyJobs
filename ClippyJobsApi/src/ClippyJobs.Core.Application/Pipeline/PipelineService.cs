using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Jobs;

namespace ClippyJobs.Core.Application.Pipeline;

public class PipelineService(
    IApplicationRepository applications,
    IPipelineReader reader,
    IJobPostingRepository postings,
    IAuditTrailReader auditTrail,
    ICurrentActorAccessor actorAccessor,
    IUnitOfWork unitOfWork)
{
    public async Task<IReadOnlyList<PipelineItemDto>> ListByPostingAsync(Guid postingId, PipelineStage? stage, CancellationToken cancellationToken)
    {
        if (await postings.GetByIdAsync(postingId, cancellationToken) is null)
        {
            throw new NotFoundException(JobPostingErrorCodes.NotFound);
        }

        var items = await reader.ListByPostingAsync(postingId, stage, cancellationToken);
        return [.. items.Select(item => new PipelineItemDto(item.ApplicationId, item.ReferenceNumber, item.CvName, item.Stage, item.SubmittedAt, FlagNames(item.Flags), item.LatestAssessment, item.HasAssessment))];
    }

    public async Task<ApplicationDetailDto> GetDetailAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var detail = await reader.GetDetailAsync(applicationId, cancellationToken)
            ?? throw new NotFoundException(PipelineErrorCodes.NotFound);
        var history = await auditTrail.ListForEntityAsync(nameof(JobApplication), applicationId, cancellationToken);
        var flags = FlagNames(detail.Flags);
        var assessment = await reader.GetLatestAssessmentAsync(applicationId, cancellationToken);
        var requirements = assessment is null ? [] : AssessmentMapper.RequirementsOf(await postings.GetByIdAsync(detail.JobPostingId, cancellationToken));

        return new ApplicationDetailDto(
            detail.ApplicationId,
            detail.JobPostingId,
            detail.ReferenceNumber,
            detail.CvName,
            detail.Stage,
            detail.SubmittedAt,
            flags,
            detail.SanitizedText,
            detail.RejectionReason,
            [.. history.Select(entry => new AuditEntryDto(entry.Actor, entry.Action, entry.Reason, entry.OccurredAt))],
            assessment is null ? null : AssessmentMapper.ToDto(assessment, detail.ReferenceNumber, detail.CvName, flags, requirements),
            assessment is not null);
    }

    public async Task<CvFile> GetCvAsync(Guid applicationId, CancellationToken cancellationToken) =>
        await reader.GetCvAsync(applicationId, cancellationToken) ?? throw new NotFoundException(PipelineErrorCodes.NotFound);

    public Task ShortlistAsync(Guid applicationId, CancellationToken cancellationToken) =>
        ChangeAsync(applicationId, application => application.Shortlist(actorAccessor.Current), cancellationToken);

    public Task MoveAsync(Guid applicationId, PipelineStage stage, CancellationToken cancellationToken) =>
        ChangeAsync(applicationId, application => application.MoveTo(stage, actorAccessor.Current), cancellationToken);

    public Task RejectAsync(Guid applicationId, string? reason, CancellationToken cancellationToken) =>
        ChangeAsync(applicationId, application => application.Reject(actorAccessor.Current, reason ?? string.Empty), cancellationToken);

    public async Task UnshortlistAsync(Guid applicationId, string? reason, CancellationToken cancellationToken)
    {
        var hasAssessment = await reader.HasAssessmentAsync(applicationId, cancellationToken);
        await ChangeAsync(applicationId, application => application.Unshortlist(actorAccessor.Current, hasAssessment, reason), cancellationToken);
    }

    private static string[] FlagNames(CvFlags flags) =>
        [.. Enum.GetValues<CvFlags>().Where(flag => flag != CvFlags.None && flags.HasFlag(flag)).Select(flag => flag.ToString())];

    private async Task ChangeAsync(Guid applicationId, Action<JobApplication> change, CancellationToken cancellationToken)
    {
        var application = await applications.GetByIdAsync(applicationId, cancellationToken);
        if (application is not { Purpose: ApplicationPurpose.Recruitment })
        {
            throw new NotFoundException(PipelineErrorCodes.NotFound);
        }

        change(application);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            throw new ConflictException(PipelineErrorCodes.ChangedConcurrently);
        }
    }
}
