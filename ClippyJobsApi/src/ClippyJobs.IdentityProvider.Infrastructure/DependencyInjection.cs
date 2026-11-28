using ClippyJobs.Common.Abstractions;
using ClippyJobs.IdentityProvider.Application.Tokens;
using ClippyJobs.IdentityProvider.Domain.Clients;
using ClippyJobs.IdentityProvider.Domain.Users;
using ClippyJobs.IdentityProvider.Infrastructure.Clients;
using ClippyJobs.IdentityProvider.Infrastructure.Persistence;
using ClippyJobs.IdentityProvider.Infrastructure.Provisioning;
using ClippyJobs.IdentityProvider.Infrastructure.Security;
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
        services.AddOpenIddict().AddCore(core => core.UseEntityFrameworkCore().UseDbContext<IdpDbContext>());

        services.AddScoped<IUnitOfWork>(serviceProvider => serviceProvider.GetRequiredService<IdpDbContext>());
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IClientDirectory, OpenIddictClientDirectory>();
        services.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();
        services.AddHostedService<ProvisioningHostedService>();

        return services;
    }
}
