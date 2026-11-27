using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClippyJobs.Core.Infrastructure.Persistence.Configurations;

public class ShortlistProposalConfiguration : IEntityTypeConfiguration<ShortlistProposal>
{
    public void Configure(EntityTypeBuilder<ShortlistProposal> builder)
    {
        builder.ToTable("ShortlistProposals");
        builder.HasKey(proposal => proposal.Id);
        builder.Property(proposal => proposal.Id).ValueGeneratedNever();
        builder.Property(proposal => proposal.Summary).HasMaxLength(ShortlistProposal.SummaryMaxLength);
        builder.Property(proposal => proposal.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(proposal => proposal.Status).IsConcurrencyToken();
        builder.Property(proposal => proposal.DecisionReason).HasMaxLength(ShortlistProposal.DecisionReasonMaxLength);
        builder.HasMany(proposal => proposal.Items).WithOne().HasForeignKey(item => item.ShortlistProposalId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(proposal => proposal.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
