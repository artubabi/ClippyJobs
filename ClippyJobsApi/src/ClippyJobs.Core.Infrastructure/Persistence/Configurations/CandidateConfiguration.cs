using ClippyJobs.Core.Domain.Candidates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClippyJobs.Core.Infrastructure.Persistence.Configurations;

public class CandidateConfiguration : IEntityTypeConfiguration<Candidate>
{
    public void Configure(EntityTypeBuilder<Candidate> builder)
    {
        builder.ToTable("Candidates");
        builder.HasKey(candidate => candidate.Id);
        builder.Property(candidate => candidate.Id).ValueGeneratedNever();
        builder.Property(candidate => candidate.CvName)
            .HasConversion(name => name.Value, value => CvName.Create(value))
            .HasMaxLength(CvName.MaxLength);
        builder.HasIndex(candidate => candidate.CvName).IsUnique();
        builder.HasOne(candidate => candidate.CvDocument)
            .WithOne()
            .HasForeignKey<CvDocument>(document => document.CandidateId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
    }
}
