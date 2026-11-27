using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClippyJobs.Core.Infrastructure.Persistence.Configurations;

public class ShortlistProposalItemConfiguration : IEntityTypeConfiguration<ShortlistProposalItem>
{
    public void Configure(EntityTypeBuilder<ShortlistProposalItem> builder)
    {
        builder.ToTable("ShortlistProposalItems");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.Justification).HasMaxLength(ShortlistProposal.JustificationMaxLength);
        builder.HasIndex(item => new { item.ShortlistProposalId, item.ApplicationId }).IsUnique();
        builder.HasIndex(item => new { item.ShortlistProposalId, item.Rank }).IsUnique();
        builder.HasOne<JobApplication>().WithMany().HasForeignKey(item => item.ApplicationId).OnDelete(DeleteBehavior.NoAction);
    }
}
