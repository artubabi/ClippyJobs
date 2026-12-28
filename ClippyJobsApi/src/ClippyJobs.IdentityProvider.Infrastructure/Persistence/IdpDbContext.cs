using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.IdentityProvider.Infrastructure.Persistence;

public class IdpDbContext(DbContextOptions<IdpDbContext> options) : IdentityDbContext<IdentityUser<Guid>, IdentityRole<Guid>, Guid>(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("idp");
        base.OnModelCreating(builder);
    }
}
