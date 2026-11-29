using ClippyJobs.Core.Domain.Fairness;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.Core.Infrastructure.Persistence;

public class FairnessAuditRepository(ClippyJobsDbContext context) : EfRepository<FairnessAuditRun>(context), IFairnessAuditRepository
{
    public override Task<FairnessAuditRun?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Set.Include("_pairs").Include("_results").AsSplitQuery().SingleOrDefaultAsync(run => run.Id == id, cancellationToken);

    public async Task<IReadOnlyList<FairnessAuditRun>> ListAsync(CancellationToken cancellationToken) =>
        await Set.Include("_results").AsNoTracking().OrderByDescending(run => run.CreatedAt).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<FairnessAuditRun>> ListRunningAsync(CancellationToken cancellationToken) =>
        await Set.Include("_pairs").Include("_results").AsSplitQuery().Where(run => run.Status == FairnessAuditStatus.Running).ToListAsync(cancellationToken);
}
