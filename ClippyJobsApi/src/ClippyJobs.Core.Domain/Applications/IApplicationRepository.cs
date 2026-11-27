using ClippyJobs.Core.Domain.Abstractions;

namespace ClippyJobs.Core.Domain.Applications;

public interface IApplicationRepository : IRepository<JobApplication>
{
    Task<bool> ExistsAsync(Guid candidateId, Guid jobPostingId, CancellationToken cancellationToken);

    Task<int> CountForPostingAsync(Guid jobPostingId, CancellationToken cancellationToken);

    Task<int> CountAsync(Guid jobPostingId, ApplicationPurpose purpose, PipelineStage stage, CancellationToken cancellationToken);

    /// <summary>The oldest applications (by submission time) of a posting in the given stage, tracked for changes.</summary>
    Task<IReadOnlyList<JobApplication>> ListOldestAsync(Guid jobPostingId, ApplicationPurpose purpose, PipelineStage stage, int count, CancellationToken cancellationToken);

    Task<IReadOnlyList<JobApplication>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
}
