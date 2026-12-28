using ClippyJobs.IdentityProvider.Application.Clients;
using ClippyJobs.IdentityProvider.Application.Provisioning;
using ClippyJobs.IdentityProvider.Application.Sessions;
using ClippyJobs.IdentityProvider.Application.Tokens;
using ClippyJobs.IdentityProvider.Application.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ClippyJobs.IdentityProvider.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddIdentityProviderApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ClientTokenService>();
        services.AddSingleton<TokenGrantFactory>();
        services.AddScoped<TokenExchangeService>();
        services.AddScoped<TokenService>();
        services.AddScoped<UserSessionService>();
        services.AddScoped<IdentityProvisioningService>();
        services.AddSingleton<SigningKeyService>();
        return services;
    }
}
