using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Infrastructure.Auditing;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClippyJobs.Core.Infrastructure.Persistence.Configurations;

public class ScreeningRunConfiguration : IEntityTypeConfiguration<ScreeningRun>
{
    private const string RowVersion = "RowVersion";

    public void Configure(EntityTypeBuilder<ScreeningRun> builder)
    {
        builder.ToTable("ScreeningRuns");
        builder.HasKey(run => run.Id);
        builder.Property(run => run.Id).ValueGeneratedNever();
        builder.Property(run => run.Purpose).HasConversion<string>().HasMaxLength(20);
        builder.Property(run => run.Mode).HasConversion<string>().HasMaxLength(20);
        builder.Property(run => run.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property<byte[]>(RowVersion).IsRowVersion();
        builder.Property(run => run.Version).HasAnnotation(AuditAnnotations.Ignore, true);
        builder.Property(run => run.MaxBudgetUsd).HasPrecision(10, 4);
        builder.Property(run => run.CostUsd).HasPrecision(10, 4);
        builder.Property(run => run.CanaryToken).HasMaxLength(100);
        builder.Property(run => run.Error).HasMaxLength(ScreeningRun.ErrorMaxLength);
        builder.Ignore(run => run.ApplicationIds);

        builder.HasOne<JobPosting>().WithMany().HasForeignKey(run => run.JobPostingId).OnDelete(DeleteBehavior.NoAction);

        builder.HasMany<ScreeningRunApplication>("_applications").WithOne().HasForeignKey(application => application.ScreeningRunId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(run => run.Assessments).WithOne().HasForeignKey(assessment => assessment.ScreeningRunId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(run => run.Assessments).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasOne(run => run.Proposal).WithOne().HasForeignKey<ShortlistProposal>(proposal => proposal.ScreeningRunId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(run => new { run.JobPostingId, run.CreatedAt });
        builder.HasIndex(run => new { run.Status, run.CreatedAt });
    }
}
