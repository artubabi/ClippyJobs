using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClippyJobs.Core.Infrastructure.Persistence.Configurations;

public class AssessmentConfiguration : IEntityTypeConfiguration<Assessment>
{
    public void Configure(EntityTypeBuilder<Assessment> builder)
    {
        builder.ToTable("Assessments");
        builder.HasKey(assessment => assessment.Id);
        builder.Property(assessment => assessment.Id).ValueGeneratedNever();
        builder.Property(assessment => assessment.Recommendation).HasConversion<string>().HasMaxLength(20);
        builder.Property(assessment => assessment.Rationale).HasMaxLength(Assessment.RationaleMaxLength);
        builder.HasIndex(assessment => new { assessment.ScreeningRunId, assessment.ApplicationId }).IsUnique();
        builder.HasOne<JobApplication>().WithMany().HasForeignKey(assessment => assessment.ApplicationId).OnDelete(DeleteBehavior.NoAction);
        builder.HasMany(assessment => assessment.Evidence).WithOne().HasForeignKey(evidence => evidence.AssessmentId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(assessment => assessment.Evidence).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
