using ClippyJobs.Common.Abstractions;
using ClippyJobs.IdentityProvider.Application.Tokens;
using ClippyJobs.IdentityProvider.Application.Tools;
using ClippyJobs.IdentityProvider.Domain.Clients;
using ClippyJobs.IdentityProvider.Domain.Users;
using ClippyJobs.IdentityProvider.Infrastructure.Clients;
using ClippyJobs.IdentityProvider.Infrastructure.Persistence;
using ClippyJobs.IdentityProvider.Infrastructure.Provisioning;
using ClippyJobs.IdentityProvider.Infrastructure.Security;
using ClippyJobs.IdentityProvider.Infrastructure.Tokens;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.IdentityProvider.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddIdentityProviderInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<IdpOptions>(configuration.GetSection("Idp"));
        services.AddOptions<IdpTokenOptions>()
            .Bind(configuration.GetSection("Idp:Token"))
            .Validate(IdpTokenOptions.IsValid, "Every Idp:Token:Resources entry needs an absolute http(s) URI without fragment or user information (once), an audience, scope names without spaces and a positive lifetime.")
            .ValidateOnStart();

        services.AddDbContext<IdpDbContext>(options => options
            .UseSqlServer(configuration.GetConnectionString("Idp"))
            .UseOpenIddict());
        services.AddOpenIddict().AddCore(core => core.UseEntityFrameworkCore().UseDbContext<IdpDbContext>());

        services.AddScoped<IUnitOfWork>(serviceProvider => serviceProvider.GetRequiredService<IdpDbContext>());
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IClientDirectory, OpenIddictClientDirectory>();
        services.AddSingleton<ITokenPrincipalFactory, OpenIddictTokenPrincipalFactory>();
        services.AddIdentityProviderTools();
        services.AddHostedService<ProvisioningHostedService>();

        return services;
    }

    // The command-line helpers run before the host is built and must work without a database
    public static IServiceCollection AddIdentityProviderTools(this IServiceCollection services)
    {
        services.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();
        services.AddSingleton<ISigningKeyGenerator, RsaSigningKeyGenerator>();
        return services;
    }
}
