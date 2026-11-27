using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.Core.Infrastructure.Auditing;

public class AuditTrailReader(ClippyJobsDbContext context) : IAuditTrailReader
{
    public async Task<IReadOnlyList<AuditLogEntry>> ListForEntityAsync(string entityType, Guid entityId, CancellationToken cancellationToken)
    {
        var id = entityId.ToString();
        return await context.Set<AuditLogEntry>().AsNoTracking()
            .Where(entry => entry.EntityType == entityType && entry.EntityId == id)
            .OrderBy(entry => entry.OccurredAt)
            .ToListAsync(cancellationToken);
    }
}
