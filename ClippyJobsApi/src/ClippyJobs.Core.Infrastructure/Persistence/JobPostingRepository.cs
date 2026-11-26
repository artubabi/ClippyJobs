using ClippyJobs.Core.Domain.Jobs;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.Core.Infrastructure.Persistence;

public class JobPostingRepository(ClippyJobsDbContext context) : EfRepository<JobPosting>(context), IJobPostingRepository
{
    public override Task<JobPosting?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Set.Include(posting => posting.Requirements).SingleOrDefaultAsync(posting => posting.Id == id, cancellationToken);

    public async Task<IReadOnlyList<JobPosting>> ListAsync(JobStatus? status, CancellationToken cancellationToken)
    {
        var query = Set.Include(posting => posting.Requirements).AsQueryable();
        if (status is not null)
        {
            query = query.Where(posting => posting.Status == status);
        }

        return await query.OrderByDescending(posting => posting.CreatedAt).ToListAsync(cancellationToken);
    }
}
