using System.Security.Claims;
using System.Text.Json;
using ClippyJobs.IdentityProvider.Application.Tokens;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ClippyJobs.IdentityProvider.Infrastructure.Tokens;

public class OpenIddictTokenPrincipalFactory : ITokenPrincipalFactory
{
    public const string ActorClaim = "act";

    public ClaimsPrincipal Create(TokenGrant grant)
    {
        var identity = new ClaimsIdentity(TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);
        identity.AddClaim(new Claim(Claims.Subject, grant.Subject));
        foreach (var role in grant.Roles)
        {
            identity.AddClaim(new Claim(Claims.Role, role));
        }

        if (grant.Actor is not null)
        {
            identity.AddClaim(new Claim(ActorClaim, JsonSerializer.Serialize(new Dictionary<string, string> { [Claims.Subject] = grant.Actor }), JsonClaimValueTypes.Json));
        }

        var principal = new ClaimsPrincipal(identity);
        principal.SetAudiences(grant.Audience);
        if (grant.Scopes is { Count: > 0 })
        {
            principal.SetScopes(grant.Scopes);
        }

        principal.SetAccessTokenLifetime(grant.Lifetime);
        principal.SetDestinations(_ => [Destinations.AccessToken]);
        return principal;
    }
}
