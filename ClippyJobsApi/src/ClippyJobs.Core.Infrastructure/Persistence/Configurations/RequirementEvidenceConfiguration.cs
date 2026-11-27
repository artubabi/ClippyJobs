using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClippyJobs.Core.Infrastructure.Persistence.Configurations;

public class RequirementEvidenceConfiguration : IEntityTypeConfiguration<RequirementEvidence>
{
    public void Configure(EntityTypeBuilder<RequirementEvidence> builder)
    {
        builder.ToTable("RequirementEvidence");
        builder.HasKey(evidence => evidence.Id);
        builder.Property(evidence => evidence.Id).ValueGeneratedNever();
        builder.Property(evidence => evidence.Level).HasConversion<string>().HasMaxLength(20);
        builder.Property(evidence => evidence.CvQuote).HasMaxLength(RequirementEvidence.CvQuoteMaxLength);
        builder.HasIndex(evidence => new { evidence.AssessmentId, evidence.RequirementId }).IsUnique();
    }
}
