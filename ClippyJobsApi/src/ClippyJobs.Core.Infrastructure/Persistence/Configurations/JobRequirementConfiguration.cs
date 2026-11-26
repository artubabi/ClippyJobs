using ClippyJobs.Core.Domain.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClippyJobs.Core.Infrastructure.Persistence.Configurations;

public class JobRequirementConfiguration : IEntityTypeConfiguration<JobRequirement>
{
    public void Configure(EntityTypeBuilder<JobRequirement> builder)
    {
        builder.ToTable("JobRequirements");
        builder.HasKey(requirement => requirement.Id);
        builder.Property(requirement => requirement.Id).ValueGeneratedNever();
        builder.Property(requirement => requirement.Description).HasMaxLength(JobRequirement.DescriptionMaxLength);
        builder.Property(requirement => requirement.Kind).HasConversion<string>().HasMaxLength(20);
    }
}
