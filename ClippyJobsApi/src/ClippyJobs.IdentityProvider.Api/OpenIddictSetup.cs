using System.Security.Cryptography;
using ClippyJobs.IdentityProvider.Infrastructure.Provisioning;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ClippyJobs.IdentityProvider.Api;

public static class OpenIddictSetup
{
    public const string AuthorizationEndpointPath = "/connect/authorize";
    public const string TokenEndpointPath = "/connect/token";

    /// <summary>The application redeems a code at once.</summary>
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddIdpOpenIddict(this IServiceCollection services)
    {
        services.AddOpenIddict()
            .AddServer(server =>
            {
                server.SetAuthorizationEndpointUris(AuthorizationEndpointPath).SetTokenEndpointUris(TokenEndpointPath);
                server.AllowAuthorizationCodeFlow().AllowClientCredentialsFlow().AllowTokenExchangeFlow();
                server.RequireProofKeyForCodeExchange();
                // "plain" sends the verifier itself, so it protects nothing
                server.Configure(options => options.CodeChallengeMethods.Remove(CodeChallengeMethods.Plain));
                // Registered by default. Nobody needs an ID token, and it would get a row in the token table.
                server.Configure(options => options.Scopes.Remove(Scopes.OpenId));
                server.SetAuthorizationCodeLifetime(CodeLifetime);
                server.DisableAccessTokenEncryption();
                server.AddEphemeralEncryptionKey();
                server.DisableAuthorizationStorage();

                // A code is single-use only with a stored entry, so token storage must stay on. Access tokens need no row.
                server.AddEventHandler<OpenIddictServerEvents.GenerateTokenContext>(handler => handler
                    .UseInlineHandler(context =>
                    {
                        if (context.TokenType is TokenTypeIdentifiers.AccessToken)
                        {
                            context.CreateTokenEntry = false;
                        }

                        return ValueTask.CompletedTask;
                    })
                    .SetOrder(int.MinValue));

                server.UseAspNetCore()
                    .EnableAuthorizationEndpointPassthrough()
                    .EnableTokenEndpointPassthrough();
            });

        services.AddOptions<OpenIddictServerOptions>()
            .Configure<IOptions<IdpOptions>>((server, idp) =>
            {
                server.Issuer = new Uri(idp.Value.Issuer);
                server.SigningCredentials.Add(LoadSigningCredentials(idp.Value.SigningKeyPem));
                foreach (var audience in idp.Value.ExchangeAudiences)
                {
                    server.Audiences.Add(audience);
                }

                foreach (var scope in idp.Value.ExchangeScopes)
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
