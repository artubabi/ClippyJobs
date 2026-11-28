using ClippyJobs.IdentityProvider.Application.Authentication;
using ClippyJobs.IdentityProvider.Application.Clients;
using ClippyJobs.IdentityProvider.Application.Provisioning;
using ClippyJobs.IdentityProvider.Application.Tokens;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.IdentityProvider.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddIdentityProviderApplication(this IServiceCollection services)
    {
        services.AddScoped<UserAuthenticationService>();
        services.AddScoped<ClientTokenService>();
        services.AddSingleton<TokenGrantFactory>();
        services.AddScoped<IdentityProvisioningService>();
        return services;
    }
}
