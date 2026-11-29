using ClippyJobs.IdentityProvider.Application.Authentication;
using ClippyJobs.IdentityProvider.Application.Clients;
using ClippyJobs.IdentityProvider.Application.Provisioning;
using ClippyJobs.IdentityProvider.Application.Tokens;
using ClippyJobs.IdentityProvider.Application.Tools;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.IdentityProvider.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddIdentityProviderApplication(this IServiceCollection services)
    {
        services.AddScoped<UserAuthenticationService>();
        services.AddScoped<ClientTokenService>();
        services.AddSingleton<TokenGrantFactory>();
        services.AddScoped<TokenService>();
        services.AddScoped<IdentityProvisioningService>();
        services.AddSingleton<PasswordHashService>();
        services.AddSingleton<SigningKeyService>();
        return services;
    }
}
