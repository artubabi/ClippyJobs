using ClippyJobs.Core.Domain.Abstractions;

namespace ClippyJobs.Core.Domain.Fairness;

public interface IFairnessAuditRepository : IRepository<FairnessAuditRun>
{
    /// <summary>All audits, newest first, with their results but without the pairs.</summary>
    Task<IReadOnlyList<FairnessAuditRun>> ListAsync(CancellationToken cancellationToken);
}
