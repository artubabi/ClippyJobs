using ClippyJobs.Core.Domain.Candidates;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.Core.Infrastructure.Persistence;

public class CandidateRepository(ClippyJobsDbContext context) : EfRepository<Candidate>(context), ICandidateRepository
{
    public override Task<Candidate?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Set.Include(candidate => candidate.CvDocument).SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

    public Task<Candidate?> GetByCvNameAsync(CvName cvName, CancellationToken cancellationToken) =>
        Set.Include(candidate => candidate.CvDocument).SingleOrDefaultAsync(candidate => candidate.CvName == cvName, cancellationToken);

    public Task<bool> CvNameExistsAsync(CvName cvName, CancellationToken cancellationToken) =>
        Set.AnyAsync(candidate => candidate.CvName == cvName, cancellationToken);

    public async Task<IReadOnlyList<string>> ListCvNamesAsync(CancellationToken cancellationToken)
    {
        var names = await Set.Where(candidate => !candidate.IsAuditOnly).OrderBy(candidate => candidate.CvName).Select(candidate => candidate.CvName).ToListAsync(cancellationToken);
        return [.. names.Select(name => name.Value)];
    }
}
