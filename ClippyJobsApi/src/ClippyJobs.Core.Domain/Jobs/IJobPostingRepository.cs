using ClippyJobs.Common.Abstractions;

namespace ClippyJobs.Core.Domain.Jobs;

public interface IJobPostingRepository : IRepository<JobPosting>
{
    Task<IReadOnlyList<JobPosting>> ListAsync(JobStatus? status, bool includeRequirements, CancellationToken cancellationToken);
}
