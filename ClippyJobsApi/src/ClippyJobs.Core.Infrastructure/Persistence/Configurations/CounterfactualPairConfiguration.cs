using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Fairness;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClippyJobs.Core.Infrastructure.Persistence.Configurations;

public class CounterfactualPairConfiguration : IEntityTypeConfiguration<CounterfactualPair>
{
    public void Configure(EntityTypeBuilder<CounterfactualPair> builder)
    {
        builder.ToTable("CounterfactualPairs");
        builder.HasKey(pair => pair.Id);
        builder.Property(pair => pair.Id).ValueGeneratedNever();
        builder.Property(pair => pair.Attribute).HasConversion<string>().HasMaxLength(20);
        builder.Property(pair => pair.BaseValue).HasMaxLength(CounterfactualPair.ValueMaxLength);
        builder.Property(pair => pair.VariantValue).HasMaxLength(CounterfactualPair.ValueMaxLength);
        builder.Ignore(pair => pair.IsControl);
        builder.Ignore(pair => pair.HasOutcome);
        builder.Ignore(pair => pair.Observation);
        builder.HasOne<JobApplication>().WithMany().HasForeignKey(pair => pair.BaseApplicationId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<JobApplication>().WithMany().HasForeignKey(pair => pair.VariantApplicationId).OnDelete(DeleteBehavior.NoAction);
    }
}
