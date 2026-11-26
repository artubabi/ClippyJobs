using ClippyJobs.Core.Domain.Abstractions;

namespace ClippyJobs.Core.Domain.Auditing;

public class AuditLogEntry : Entity<Guid>
{
    private AuditLogEntry()
        : base(Guid.Empty)
    {
        Action = string.Empty;
        EntityType = string.Empty;
        EntityId = string.Empty;
    }

    private AuditLogEntry(
        Actor actor,
        string action,
        string entityType,
        string entityId,
        string? reason,
        string? correlationId,
        DateTimeOffset occurredAt)
        : base(Guid.NewGuid())
    {
        Actor = actor;
        Action = action;
        EntityType = entityType;
        EntityId = entityId;
        Reason = reason;
        CorrelationId = correlationId;
        OccurredAt = occurredAt;
    }

    public Actor Actor { get; private set; }

    public string Action { get; private set; }

    public string EntityType { get; private set; }

    public string EntityId { get; private set; }

    public string? Reason { get; private set; }

    public string? CorrelationId { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public static AuditLogEntry Create(
        Actor actor,
        string action,
        string entityType,
        string entityId,
        string? reason,
        string? correlationId,
        DateTimeOffset occurredAt) =>
        new(actor, action, entityType, entityId, reason, correlationId, occurredAt);
}
