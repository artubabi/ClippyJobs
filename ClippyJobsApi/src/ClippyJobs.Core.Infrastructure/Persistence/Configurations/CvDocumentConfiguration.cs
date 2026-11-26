using ClippyJobs.Core.Domain.Candidates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClippyJobs.Core.Infrastructure.Persistence.Configurations;

public class CvDocumentConfiguration : IEntityTypeConfiguration<CvDocument>
{
    public void Configure(EntityTypeBuilder<CvDocument> builder)
    {
        builder.ToTable("CvDocuments");
        builder.HasKey(document => document.Id);
        builder.Property(document => document.Id).ValueGeneratedNever();
        builder.Property(document => document.OriginalPdf).HasColumnType("varbinary(max)");
        builder.Property(document => document.ExtractedText).HasColumnType("nvarchar(max)");
        builder.Property(document => document.SanitizedText).HasColumnType("nvarchar(max)").IsRequired();
        builder.Ignore(document => document.IsSuspicious);
    }
}
