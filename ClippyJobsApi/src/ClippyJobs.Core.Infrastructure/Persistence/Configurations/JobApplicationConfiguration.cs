using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Core.Domain.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClippyJobs.Core.Infrastructure.Persistence.Configurations;

public class JobApplicationConfiguration : IEntityTypeConfiguration<JobApplication>
{
    public void Configure(EntityTypeBuilder<JobApplication> builder)
    {
        builder.ToTable("Applications");
        builder.HasKey(application => application.Id);
        builder.Property(application => application.Id).ValueGeneratedNever();
        builder.Property(application => application.Purpose).HasConversion<string>().HasMaxLength(20);
        builder.Property(application => application.Stage).HasConversion<string>().HasMaxLength(20);
        builder.Property(application => application.Stage).IsConcurrencyToken();
        builder.Property(application => application.ReferenceNumber)
            .HasConversion(number => number.Value, value => ReferenceNumber.Parse(value))
            .HasMaxLength(ReferenceNumber.Length);
        builder.Property(application => application.RejectionReason).HasMaxLength(JobApplication.MaxReasonLength);
        builder.HasIndex(application => application.ReferenceNumber).IsUnique();
        builder.HasIndex(application => new { application.CandidateId, application.JobPostingId })
            .IsUnique()
            .HasFilter("[Stage] <> N'Rejected'")
            .HasDatabaseName("UX_Applications_Candidate_Posting_Active");
        builder.HasIndex(application => new { application.JobPostingId, application.Stage, application.SubmittedAt });
        builder.HasOne<Candidate>().WithMany().HasForeignKey(application => application.CandidateId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<JobPosting>().WithMany().HasForeignKey(application => application.JobPostingId).OnDelete(DeleteBehavior.NoAction);
    }
}
