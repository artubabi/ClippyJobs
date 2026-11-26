using ClippyJobs.IdentityProvider.Infrastructure.Users;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.IdentityProvider.Infrastructure.Persistence;

public class IdpDbContext(DbContextOptions<IdpDbContext> options) : DbContext(options)
{
    public DbSet<IdpUser> Users => Set<IdpUser>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("idp");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdpDbContext).Assembly);
    }
}
