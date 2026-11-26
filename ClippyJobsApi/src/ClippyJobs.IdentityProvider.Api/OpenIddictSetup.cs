using System.Security.Cryptography;
using ClippyJobs.IdentityProvider.Infrastructure.Persistence;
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
            .AddCore(core => core.UseEntityFrameworkCore().UseDbContext<IdpDbContext>())
            .AddServer(server =>
            {
                server.SetTokenEndpointUris(TokenEndpointPath);
                server.AllowPasswordFlow().AllowClientCredentialsFlow();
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
            .Configure<IOptions<IdpOptions>>((server, idp) =>
            {
                server.Issuer = new Uri(idp.Value.Issuer);
                server.SigningCredentials.Add(LoadSigningCredentials(idp.Value.SigningKeyPem));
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
