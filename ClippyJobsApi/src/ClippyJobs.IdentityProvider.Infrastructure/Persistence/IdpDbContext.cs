using ClippyJobs.Common.Abstractions;
using ClippyJobs.IdentityProvider.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.IdentityProvider.Infrastructure.Persistence;

public class IdpDbContext(DbContextOptions<IdpDbContext> options) : DbContext(options), IUnitOfWork
{
    public DbSet<User> Users => Set<User>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("idp");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdpDbContext).Assembly);
    }
}
