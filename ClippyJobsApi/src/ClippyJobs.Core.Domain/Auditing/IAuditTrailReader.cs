namespace ClippyJobs.Core.Domain.Auditing;

public interface IAuditTrailReader
{
    Task<IReadOnlyList<AuditLogEntry>> ListForEntityAsync(string entityType, Guid entityId, CancellationToken cancellationToken);
}
