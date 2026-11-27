using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClippyJobs.Core.Infrastructure.Persistence.Configurations;

public class ScreeningRunApplicationConfiguration : IEntityTypeConfiguration<ScreeningRunApplication>
{
    public void Configure(EntityTypeBuilder<ScreeningRunApplication> builder)
    {
        builder.ToTable("ScreeningRunApplications");
        builder.HasKey(application => new { application.ScreeningRunId, application.ApplicationId });
        builder.HasOne<JobApplication>().WithMany().HasForeignKey(application => application.ApplicationId).OnDelete(DeleteBehavior.NoAction);
    }
}
