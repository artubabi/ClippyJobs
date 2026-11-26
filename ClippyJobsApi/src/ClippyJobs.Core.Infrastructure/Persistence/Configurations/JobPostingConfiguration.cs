using ClippyJobs.Core.Domain.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClippyJobs.Core.Infrastructure.Persistence.Configurations;

public class JobPostingConfiguration : IEntityTypeConfiguration<JobPosting>
{
    public void Configure(EntityTypeBuilder<JobPosting> builder)
    {
        builder.ToTable("JobPostings");
        builder.HasKey(posting => posting.Id);
        builder.Property(posting => posting.Id).ValueGeneratedNever();
        builder.Property(posting => posting.Title).HasMaxLength(JobPosting.TitleMaxLength);
        builder.Property(posting => posting.Description).HasMaxLength(JobPosting.DescriptionMaxLength);
        builder.Property(posting => posting.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasMany(posting => posting.Requirements)
            .WithOne()
            .HasForeignKey(requirement => requirement.JobPostingId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(posting => posting.Requirements).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
