using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.Core.Infrastructure.Persistence;

public class ScreeningRunRepository(ClippyJobsDbContext context) : EfRepository<ScreeningRun>(context), IScreeningRunRepository
{
    public override Task<ScreeningRun?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Aggregate().SingleOrDefaultAsync(run => run.Id == id, cancellationToken);

    public Task<ScreeningRun?> GetByProposalIdAsync(Guid proposalId, CancellationToken cancellationToken) =>
        Aggregate().SingleOrDefaultAsync(run => run.Proposal != null && run.Proposal.Id == proposalId, cancellationToken);

    public async Task<IReadOnlyList<RunBudgetUsage>> ListBudgetUsageSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
        await Set.AsNoTracking()
            .Where(run => run.Purpose == ApplicationPurpose.Recruitment)
            .Where(run => run.CreatedAt >= since || run.Status == ScreeningRunStatus.Pending || run.Status == ScreeningRunStatus.Running)
            .Select(run => new RunBudgetUsage(run.Status, run.CostUsd, run.MaxBudgetUsd))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ScreeningRun>> ListUnfinishedCreatedBeforeAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken) =>
        await Set
            .Where(run => (run.Status == ScreeningRunStatus.Pending || run.Status == ScreeningRunStatus.Running) && run.CreatedAt < createdBefore)
            .ToListAsync(cancellationToken);

    private IQueryable<ScreeningRun> Aggregate() =>
        Set.Include("_applications")
            .Include(run => run.Assessments).ThenInclude(assessment => assessment.Evidence)
            .Include(run => run.Proposal).ThenInclude(proposal => proposal!.Items)
            .AsSplitQuery();
}
