namespace ClippyJobs.Core.Domain.Auditing;

public interface IHasAuditReason
{
    string? AuditReason { get; }
}
