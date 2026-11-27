using ClippyJobs.Core.Domain.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Core.Domain.Exceptions;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Application.Screening;

public class AgentToolService(
    IScreeningRunRepository runs,
    IJobPostingRepository postings,
    IApplicationRepository applications,
    IScreeningCvReader cvReader,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public async Task<AgentJobDto> GetJobAsync(Guid runId, CancellationToken cancellationToken)
    {
        var run = await LoadActiveRunAsync(runId, cancellationToken);
        var posting = await LoadPostingAsync(run, cancellationToken);

        return new AgentJobDto(
            posting.Title,
            posting.Description,
            [.. posting.Requirements.Select(requirement => new AgentRequirementDto(requirement.Id, requirement.Description, requirement.Kind, requirement.Weight))]);
    }

    public async Task<AgentApplicationsDto> ListApplicationsAsync(Guid runId, CancellationToken cancellationToken)
    {
        var run = await LoadActiveRunAsync(runId, cancellationToken);
        return new AgentApplicationsDto([.. run.ApplicationIds.Select(id => new AgentApplicationDto(id))]);
    }

    public async Task<AgentCvDto> GetCvAsync(Guid runId, Guid applicationId, CancellationToken cancellationToken)
    {
        var run = await LoadActiveRunAsync(runId, cancellationToken);
        EnsureIncluded(run, applicationId);
        var cv = await LoadCvAsync(applicationId, cancellationToken);
        return new AgentCvDto(applicationId, cv.SanitizedText, FlagNames(cv.Flags));
    }

    public async Task<AssessmentAcceptedDto> SubmitAssessmentAsync(Guid runId, AssessmentSubmission submission, CancellationToken cancellationToken)
    {
        var run = await LoadActiveRunAsync(runId, cancellationToken);
        EnsureIncluded(run, submission.ApplicationId);

        var posting = await LoadPostingAsync(run, cancellationToken);
        var cv = await LoadCvAsync(submission.ApplicationId, cancellationToken);
        var assessment = AssessmentValidator.Validate(submission, posting.Requirements, cv.SanitizedText, cv.Flags, run.CanaryToken);

        run.RecordAssessment(assessment);

        var application = await applications.GetByIdAsync(submission.ApplicationId, cancellationToken)
            ?? throw new NotFoundException(ScreeningErrorCodes.ApplicationNotFound);
        if (application.Stage == PipelineStage.New)
        {
            application.MarkAssessed();
        }

        await SaveAsync(cancellationToken);
        return new AssessmentAcceptedDto(submission.ApplicationId);
    }

    public async Task<ShortlistProposalAcceptedDto> ProposeShortlistAsync(Guid runId, ShortlistProposalSubmission submission, CancellationToken cancellationToken)
    {
        var run = await LoadActiveRunAsync(runId, cancellationToken);

        var items = (submission.Items ?? []).Select(item => ShortlistProposalItem.Create(item.ApplicationId, item.Rank, item.Justification ?? string.Empty));
        var proposal = ShortlistProposal.Create(items, submission.Summary ?? string.Empty);
        run.ProposeShortlist(proposal);

        await SaveAsync(cancellationToken);
        return new ShortlistProposalAcceptedDto(proposal.Id);
    }

    public async Task CompleteAsync(Guid runId, CompletionRequest request, CancellationToken cancellationToken)
    {
        var run = await LoadActiveRunAsync(runId, cancellationToken);

        run.Complete(request.Status ?? default, request.Turns, request.CostUsd, clock, request.Error);

        await SaveAsync(cancellationToken);
    }

    private static string[] FlagNames(CvFlags flags) =>
        [.. Enum.GetValues<CvFlags>().Where(flag => flag != CvFlags.None && flags.HasFlag(flag)).Select(flag => flag.ToString())];

    private static void EnsureIncluded(ScreeningRun run, Guid applicationId)
    {
        if (!run.Includes(applicationId))
        {
            throw new NotFoundException(ScreeningErrorCodes.ApplicationNotFound);
        }
    }

    private async Task<ScreeningRun> LoadActiveRunAsync(Guid runId, CancellationToken cancellationToken)
    {
        var run = await runs.GetByIdAsync(runId, cancellationToken) ?? throw new NotFoundException(ScreeningErrorCodes.RunNotFound);
        run.EnsureAcceptsToolCalls();
        return run;
    }

    private async Task<JobPosting> LoadPostingAsync(ScreeningRun run, CancellationToken cancellationToken) =>
        await postings.GetByIdAsync(run.JobPostingId, cancellationToken) ?? throw new NotFoundException(JobPostingErrorCodes.NotFound);

    private async Task<ScreeningCv> LoadCvAsync(Guid applicationId, CancellationToken cancellationToken) =>
        await cvReader.GetCvAsync(applicationId, cancellationToken) ?? throw new NotFoundException(ScreeningErrorCodes.ApplicationNotFound);

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException exception)
        {
            throw new ConflictException(exception.ConstraintName.Contains("ShortlistProposals", StringComparison.Ordinal)
                ? ScreeningErrorCodes.ProposalExists
                : ScreeningErrorCodes.AlreadyAssessed);
        }
        catch (ConcurrencyConflictException)
        {
            throw new ConflictException(ScreeningErrorCodes.ChangedConcurrently);
        }
    }
}
