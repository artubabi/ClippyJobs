using System.Security.Claims;
using ClippyJobs.IdentityProvider.Application.Tokens;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ClippyJobs.IdentityProvider.Infrastructure.Tokens;

public class OpenIddictTokenPrincipalFactory : ITokenPrincipalFactory
{
    public ClaimsPrincipal Create(TokenGrant grant)
    {
        var identity = new ClaimsIdentity(TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);
        identity.AddClaim(new Claim(Claims.Subject, grant.Subject));
        foreach (var role in grant.Roles)
        {
            identity.AddClaim(new Claim(Claims.Role, role));
        }

        var principal = new ClaimsPrincipal(identity);
        principal.SetAudiences(grant.Audience);
        principal.SetAccessTokenLifetime(grant.Lifetime);
        principal.SetDestinations(_ => [Destinations.AccessToken]);
        return principal;
    }
}
