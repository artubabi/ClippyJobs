using ClippyJobs.Core.Domain.Applications;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.Core.Infrastructure.Persistence;

public class ApplicationRepository(ClippyJobsDbContext context) : EfRepository<JobApplication>(context), IApplicationRepository
{
    public Task<bool> ExistsAsync(Guid candidateId, Guid jobPostingId, CancellationToken cancellationToken) =>
        Set.AnyAsync(application => application.CandidateId == candidateId && application.JobPostingId == jobPostingId, cancellationToken);

    public Task<int> CountForPostingAsync(Guid jobPostingId, CancellationToken cancellationToken) =>
        Set.CountAsync(application => application.JobPostingId == jobPostingId, cancellationToken);
}
