using ClippyJobs.Common.Abstractions;

namespace ClippyJobs.Core.Domain.Applications;

public interface IApplicationRepository : IRepository<JobApplication>
{
    /// <summary>Whether the CV has an application for the posting in any stage except <c>Rejected</c> (ADR-015).</summary>
    Task<bool> ExistsActiveAsync(Guid candidateId, Guid jobPostingId, CancellationToken cancellationToken);

    /// <summary>Whether the CV ever applied to the posting, in any stage. Lets the demo seeder stay idempotent after a rejection.</summary>
    Task<bool> ExistsAnyAsync(Guid candidateId, Guid jobPostingId, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> ListActiveCvNamesAsync(Guid jobPostingId, CancellationToken cancellationToken);

    Task<int> CountForPostingAsync(Guid jobPostingId, CancellationToken cancellationToken);

    Task<int> CountAsync(Guid jobPostingId, ApplicationPurpose purpose, PipelineStage stage, CancellationToken cancellationToken);

    /// <summary>The oldest applications (by submission time) of a posting in the given stage, tracked for changes.</summary>
    Task<IReadOnlyList<JobApplication>> ListOldestAsync(Guid jobPostingId, ApplicationPurpose purpose, PipelineStage stage, int count, CancellationToken cancellationToken);

    Task<IReadOnlyList<JobApplication>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
}
