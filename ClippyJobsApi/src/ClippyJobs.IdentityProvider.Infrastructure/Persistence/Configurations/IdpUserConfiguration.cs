using ClippyJobs.IdentityProvider.Infrastructure.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClippyJobs.IdentityProvider.Infrastructure.Persistence.Configurations;

public class IdpUserConfiguration : IEntityTypeConfiguration<IdpUser>
{
    public void Configure(EntityTypeBuilder<IdpUser> builder)
    {
        builder.ToTable("Users");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.Login).HasMaxLength(256);
        builder.HasIndex(u => u.Login).IsUnique();
        builder.Property(u => u.PasswordHash).HasMaxLength(512);
        builder.Ignore(u => u.RoleNames);
        builder.HasMany(u => u.Roles).WithOne().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(u => u.Roles).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
