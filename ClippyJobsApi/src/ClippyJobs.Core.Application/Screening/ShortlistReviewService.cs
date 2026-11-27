using ClippyJobs.Core.Domain.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Core.Domain.Exceptions;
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
        run.Proposal!.Accept(applicationIds, run.ApplicationIds, actor, clock);

        // Applications that are not selected stay where they are. Nothing is rejected here (ADR-007).
        var selected = await applications.ListByIdsAsync([.. applicationIds.Distinct()], cancellationToken);
        foreach (var application in selected.Where(application => application.Stage != PipelineStage.Shortlisted))
        {
            application.Shortlist(actor);
        }

        await SaveAsync(cancellationToken);
    }

    public async Task DismissAsync(Guid proposalId, string? reason, CancellationToken cancellationToken)
    {
        var run = await FindRunAsync(proposalId, cancellationToken);
        run.Proposal!.Dismiss(actorAccessor.Current, reason ?? string.Empty, clock);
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
        catch (ConcurrencyConflictException)
        {
            throw new ConflictException(ScreeningErrorCodes.ShortlistAlreadyDecided);
        }
    }
}
