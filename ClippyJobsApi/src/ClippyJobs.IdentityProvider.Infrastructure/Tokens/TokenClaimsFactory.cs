using System.Security.Claims;
using ClippyJobs.IdentityProvider.Infrastructure.Users;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using Microsoft.IdentityModel.Tokens;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ClippyJobs.IdentityProvider.Infrastructure.Tokens;

public class TokenClaimsFactory(IOptions<IdpTokenOptions> options)
{
    public ClaimsPrincipal ForUser(IdpUser user) =>
        Build(user.Id.ToString(), user.RoleNames, TimeSpan.FromMinutes(options.Value.UserTokenLifetimeMinutes));

    public ClaimsPrincipal ForClient(string clientId, IEnumerable<string> roles) =>
        Build(clientId, roles, TimeSpan.FromMinutes(options.Value.ClientTokenLifetimeMinutes));

    private ClaimsPrincipal Build(string subject, IEnumerable<string> roles, TimeSpan lifetime)
    {
        var identity = new ClaimsIdentity(TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);
        identity.AddClaim(new Claim(Claims.Subject, subject));
        foreach (var role in roles)
        {
            identity.AddClaim(new Claim(Claims.Role, role));
        }

        var principal = new ClaimsPrincipal(identity);
        principal.SetAudiences(options.Value.Audience);
        principal.SetAccessTokenLifetime(lifetime);
        principal.SetDestinations(_ => [Destinations.AccessToken]);
        return principal;
    }
}
