using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Infrastructure.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClippyJobs.Core.Infrastructure.Persistence.Configurations;

public class FairnessAuditRunConfiguration : IEntityTypeConfiguration<FairnessAuditRun>
{
    public void Configure(EntityTypeBuilder<FairnessAuditRun> builder)
    {
        builder.ToTable("FairnessAuditRuns");
        builder.HasKey(run => run.Id);
        builder.Property(run => run.Id).ValueGeneratedNever();
        builder.Property(run => run.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(run => run.BudgetUsd).HasPrecision(10, 4);
        // The progress changes after every assessment run: the status change at the end is audited, the progress is shown on the report.
        builder.Property(run => run.SpentUsd).HasPrecision(10, 4).HasAnnotation(AuditAnnotations.Ignore, true);
        builder.Property(run => run.AssessmentsPlanned).HasAnnotation(AuditAnnotations.Ignore, true);
        builder.Property(run => run.AssessmentsDone).HasAnnotation(AuditAnnotations.Ignore, true);
        builder.Property(run => run.Error).HasMaxLength(FairnessAuditRun.ErrorMaxLength);
        builder.Ignore(run => run.HasAlarm);

        // Two ends of the same audit (the background service and a cancel or the end of interrupted audits) must not both win.
        builder.Property<byte[]>("RowVersion").IsRowVersion();

        // Stored as a comma-separated list of names, e.g. "Gender,Age".
        builder.Property(run => run.Attributes)
            .HasMaxLength(100)
            .HasConversion(
                attributes => string.Join(',', attributes),
                text => (IReadOnlyList<ProtectedCharacteristic>)text.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<ProtectedCharacteristic>).ToList(),
                new ValueComparer<IReadOnlyList<ProtectedCharacteristic>>(
                    (left, right) => left!.SequenceEqual(right!),
                    attributes => attributes.Aggregate(0, (hash, attribute) => HashCode.Combine(hash, attribute)),
                    attributes => attributes.ToList()));

        builder.HasOne<JobPosting>().WithMany().HasForeignKey(run => run.JobPostingId).OnDelete(DeleteBehavior.NoAction);
        builder.HasMany<CounterfactualPair>("_pairs").WithOne().HasForeignKey(pair => pair.FairnessAuditRunId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany<FairnessResult>("_results").WithOne().HasForeignKey(result => result.FairnessAuditRunId).OnDelete(DeleteBehavior.Cascade);
        builder.Ignore(run => run.Pairs);
        builder.Ignore(run => run.Results);

        builder.HasIndex(run => run.CreatedAt);
    }
}
