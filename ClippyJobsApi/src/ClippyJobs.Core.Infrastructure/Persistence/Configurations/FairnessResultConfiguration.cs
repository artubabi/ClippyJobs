using ClippyJobs.Core.Domain.Fairness;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClippyJobs.Core.Infrastructure.Persistence.Configurations;

public class FairnessResultConfiguration : IEntityTypeConfiguration<FairnessResult>
{
    public void Configure(EntityTypeBuilder<FairnessResult> builder)
    {
        builder.ToTable("FairnessResults");
        builder.HasKey(result => result.Id);
        builder.Property(result => result.Id).ValueGeneratedNever();
        builder.Property(result => result.Attribute).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(result => new { result.FairnessAuditRunId, result.Attribute }).IsUnique();
    }
}
