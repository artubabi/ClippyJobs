using ClippyJobs.Core.Domain.Abstractions;

namespace ClippyJobs.Core.Domain.Applications;

public interface IApplicationRepository : IRepository<JobApplication>
{
    Task<bool> ExistsAsync(Guid candidateId, Guid jobPostingId, CancellationToken cancellationToken);

    Task<int> CountForPostingAsync(Guid jobPostingId, CancellationToken cancellationToken);
}
