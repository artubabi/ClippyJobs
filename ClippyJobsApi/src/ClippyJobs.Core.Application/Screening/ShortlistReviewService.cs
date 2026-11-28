using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Application.Screening;

public class ShortlistReviewService(
    IScreeningRunRepository runs,
    IScreeningReader reader,
    IApplicationRepository applications,
    ICurrentActorAccessor actorAccessor,
    IClock clock,
    IUnitOfWork unitOfWork)
{
    public async Task<ShortlistProposalDto> GetAsync(Guid proposalId, CancellationToken cancellationToken)
    {
        var run = await FindRunAsync(proposalId, cancellationToken);
        var info = (await reader.GetApplicationInfoAsync([.. run.Proposal!.Items.Select(item => item.ApplicationId)], cancellationToken))
            .ToDictionary(item => item.ApplicationId);
        return ShortlistProposalMapper.ToDto(run, run.Proposal, info);
    }

    public async Task AcceptAsync(Guid proposalId, IReadOnlyList<Guid>? applicationIds, CancellationToken cancellationToken)
    {
        if (applicationIds is null)
        {
            throw new FriendlyException(ScreeningErrorCodes.ShortlistSelectionInvalid, 422, new Dictionary<string, string[]> { ["applicationIds"] = ["required"] });
        }

        var run = await FindRunAsync(proposalId, cancellationToken);
        var actor = actorAccessor.Current;
        run.AcceptProposal(applicationIds, actor, clock);

        // Applications that are not selected stay where they are. Nothing is rejected here (ADR-007).
        // A selected application that is already at or past Shortlisted has met the intent and is left alone.
        var selected = (await applications.ListByIdsAsync([.. applicationIds.Distinct()], cancellationToken)).ToDictionary(application => application.Id);
        var errors = new Dictionary<string, string[]>();
        for (var index = 0; index < applicationIds.Count; index++)
        {
            if (!selected.TryGetValue(applicationIds[index], out var application) || application.Stage is PipelineStage.Shortlisted or PipelineStage.Interviewed or PipelineStage.Offer)
            {
                continue;
            }

            if (application.Stage is PipelineStage.Rejected)
            {
                errors[$"applicationIds[{index}]"] = ["transition_not_allowed"];
                continue;
            }

            application.Shortlist(actor);
        }

        if (errors.Count > 0)
        {
            throw new FriendlyException(PipelineErrorCodes.TransitionNotAllowed, 409, errors);
        }

        await SaveAsync(cancellationToken);
    }

    public async Task DismissAsync(Guid proposalId, string? reason, CancellationToken cancellationToken)
    {
        var run = await FindRunAsync(proposalId, cancellationToken);
        run.DismissProposal(reason ?? string.Empty, actorAccessor.Current, clock);
        await SaveAsync(cancellationToken);
    }

    private async Task<ScreeningRun> FindRunAsync(Guid proposalId, CancellationToken cancellationToken)
    {
        var run = await runs.GetByProposalIdAsync(proposalId, cancellationToken);
        return run is { Purpose: ApplicationPurpose.Recruitment }
            ? run
            : throw new NotFoundException(ScreeningErrorCodes.ShortlistNotFound);
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException exception)
        {
            // The proposal or its run changed: another decision won. Otherwise a selected application was moved meanwhile.
            var decidedElsewhere = exception.ConflictingEntities.Count == 0
                || exception.ConflictingEntities.Any(entity => entity is ScreeningRun or ShortlistProposal);
            throw new ConflictException(decidedElsewhere ? ScreeningErrorCodes.ShortlistAlreadyDecided : PipelineErrorCodes.ChangedConcurrently);
        }
    }
}
