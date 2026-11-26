using ClippyJobs.IdentityProvider.Infrastructure.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClippyJobs.IdentityProvider.Infrastructure.Persistence.Configurations;

public class IdpUserRoleConfiguration : IEntityTypeConfiguration<IdpUserRole>
{
    public void Configure(EntityTypeBuilder<IdpUserRole> builder)
    {
        builder.ToTable("UserRoles");
        builder.HasKey(r => new { r.UserId, r.Role });
        builder.Property(r => r.Role).HasMaxLength(100);
    }
}
