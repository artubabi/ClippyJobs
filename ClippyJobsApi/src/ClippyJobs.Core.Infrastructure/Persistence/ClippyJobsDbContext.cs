using ClippyJobs.Core.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.Core.Infrastructure.Persistence;

public class ClippyJobsDbContext(DbContextOptions<ClippyJobsDbContext> options) : DbContext(options), IUnitOfWork
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ClippyJobsDbContext).Assembly);
    }
}
