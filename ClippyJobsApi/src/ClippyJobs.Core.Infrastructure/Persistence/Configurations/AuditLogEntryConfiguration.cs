using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Core.Infrastructure.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClippyJobs.Core.Infrastructure.Persistence.Configurations;

public class AuditLogEntryConfiguration : IEntityTypeConfiguration<AuditLogEntry>
{
    public void Configure(EntityTypeBuilder<AuditLogEntry> builder)
    {
        builder.ToTable("AuditLogEntries");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Actor).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Action).HasMaxLength(AuditLimits.Action);
        builder.Property(e => e.EntityType).HasMaxLength(100);
        builder.Property(e => e.EntityId).HasMaxLength(100);
        builder.Property(e => e.Reason).HasMaxLength(AuditLimits.Reason);
        builder.Property(e => e.CorrelationId).HasMaxLength(AuditLimits.CorrelationId);
    }
}
