using ClippyJobs.Core.Domain.Screening;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.Core.Infrastructure.Persistence;

public class ScreeningRunRepository(ClippyJobsDbContext context) : EfRepository<ScreeningRun>(context), IScreeningRunRepository
{
    public override Task<ScreeningRun?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Set.Include("_applications")
            .Include(run => run.Assessments).ThenInclude(assessment => assessment.Evidence)
            .Include(run => run.Proposal).ThenInclude(proposal => proposal!.Items)
            .AsSplitQuery()
            .SingleOrDefaultAsync(run => run.Id == id, cancellationToken);
}
