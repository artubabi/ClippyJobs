using ClippyJobs.IdentityProvider.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.DbMigrator.DemoUsers;

public static class DependencyInjection
{
    public static IServiceCollection AddDemoUsers(this IServiceCollection services, string? connectionString)
    {
        services.AddIdentityProviderUsers(connectionString);

        // The default rules refuse a password that equals the login. They do not affect the hashing.
        services.Configure<IdentityOptions>(options =>
        {
            options.Password.RequireUppercase = false;
            options.Password.RequireDigit = false;
            options.Password.RequireNonAlphanumeric = false;
        });

        services.AddScoped<DemoUserSeeder>();
        return services;
    }
}
