using ClippyJobs.Core.Domain.Auditing;

namespace ClippyJobs.Core.Domain.Tests.Auditing;

public class AuditLogEntryTests
{
    [Fact]
    public void Create_keeps_all_values_and_generates_an_id()
    {
        var occurredAt = new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

        var entry = AuditLogEntry.Create(Actor.Recruiter, "Application.Stage: New → Rejected", "Application", "42", "too junior", "corr-1", occurredAt);

        Assert.NotEqual(Guid.Empty, entry.Id);
        Assert.Equal(Actor.Recruiter, entry.Actor);
        Assert.Equal("Application.Stage: New → Rejected", entry.Action);
        Assert.Equal("Application", entry.EntityType);
        Assert.Equal("42", entry.EntityId);
        Assert.Equal("too junior", entry.Reason);
        Assert.Equal("corr-1", entry.CorrelationId);
        Assert.Equal(occurredAt, entry.OccurredAt);
    }

    [Fact]
    public void Create_generates_a_distinct_id_each_time()
    {
        var first = AuditLogEntry.Create(Actor.System, "a", "T", "1", null, null, DateTimeOffset.UnixEpoch);
        var second = AuditLogEntry.Create(Actor.System, "a", "T", "1", null, null, DateTimeOffset.UnixEpoch);

        Assert.NotEqual(first.Id, second.Id);
    }
}
