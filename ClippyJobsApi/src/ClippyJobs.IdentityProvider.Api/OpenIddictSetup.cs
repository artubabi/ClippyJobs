using System.Security.Cryptography;
using ClippyJobs.IdentityProvider.Application.Tokens;
using ClippyJobs.IdentityProvider.Infrastructure.Provisioning;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Server;

namespace ClippyJobs.IdentityProvider.Api;

public static class OpenIddictSetup
{
    public const string TokenEndpointPath = "/connect/token";

    public static IServiceCollection AddIdpOpenIddict(this IServiceCollection services)
    {
        services.AddOpenIddict()
            .AddServer(server =>
            {
                server.SetTokenEndpointUris(TokenEndpointPath);
                server.AllowPasswordFlow().AllowClientCredentialsFlow().AllowTokenExchangeFlow();
                server.AcceptAnonymousClients();
                server.DisableAccessTokenEncryption();
                server.AddEphemeralEncryptionKey();
                server.DisableAuthorizationStorage();
                server.DisableTokenStorage();
                server.UseAspNetCore()
                    .EnableTokenEndpointPassthrough()
                    .DisableTransportSecurityRequirement();
            });

        services.AddOptions<OpenIddictServerOptions>()
            .Configure<IOptions<IdpOptions>, IOptions<IdpTokenOptions>>((server, idp, token) =>
            {
                server.Issuer = new Uri(idp.Value.Issuer);
                server.SigningCredentials.Add(LoadSigningCredentials(idp.Value.SigningKeyPem));
                foreach (var audience in idp.Value.ExchangeAudiences)
                {
                    server.Audiences.Add(audience);
                }

                // OpenIddict refuses a resource that is not registered (invalid_target)
                foreach (var resource in token.Value.Resources)
                {
                    server.Resources.Add(new Uri(resource.Uri));
                }

                foreach (var scope in idp.Value.ExchangeScopes.Concat(token.Value.ResourceScopes).Distinct(StringComparer.Ordinal))
                {
                    server.Scopes.Add(scope);
                }
            });

        return services;
    }

    public static SigningCredentials LoadSigningCredentials(string pem)
    {
        var rsa = RSA.Create();
        rsa.ImportFromPem(pem.Replace("\\n", "\n", StringComparison.Ordinal));
        var keyId = Convert.ToHexString(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo()))[..16];
        return new SigningCredentials(new RsaSecurityKey(rsa) { KeyId = keyId }, SecurityAlgorithms.RsaSha256);
    }
}
