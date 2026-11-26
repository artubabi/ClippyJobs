using ClippyJobs.IdentityProvider.Infrastructure.Persistence;
using ClippyJobs.IdentityProvider.Infrastructure.Provisioning;
using ClippyJobs.IdentityProvider.Infrastructure.Tokens;
using ClippyJobs.IdentityProvider.Infrastructure.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.IdentityProvider.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddIdentityProviderInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<IdpOptions>(configuration.GetSection("Idp"));
        services.Configure<IdpTokenOptions>(configuration.GetSection("Idp:Token"));

        services.AddDbContext<IdpDbContext>(options => options
            .UseSqlServer(configuration.GetConnectionString("Idp"))
            .UseOpenIddict());

        services.AddSingleton<IPasswordHasher<IdpUser>, PasswordHasher<IdpUser>>();
        services.AddScoped<UserCredentialValidator>();
        services.AddSingleton<TokenClaimsFactory>();
        services.AddScoped<ClientRoles>();
        services.AddScoped<IdentityProvisioner>();
        services.AddHostedService<ProvisioningHostedService>();

        return services;
    }
}
