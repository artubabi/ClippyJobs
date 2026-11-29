using ClippyJobs.Common.Abstractions;

namespace ClippyJobs.Core.Domain.Fairness;

public interface IFairnessAuditRepository : IRepository<FairnessAuditRun>
{
    /// <summary>All audits, newest first, with their results but without the pairs.</summary>
    Task<IReadOnlyList<FairnessAuditRun>> ListAsync(CancellationToken cancellationToken);

    /// <summary>The audits in <c>Running</c>, with their pairs.</summary>
    Task<IReadOnlyList<FairnessAuditRun>> ListRunningAsync(CancellationToken cancellationToken);
}
