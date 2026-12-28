using ClippyJobs.IdentityProvider.Domain.Users;
using Microsoft.Extensions.Options;

namespace ClippyJobs.IdentityProvider.Application.Tokens;

public class TokenGrantFactory(IOptions<IdpTokenOptions> options)
{
    public TokenGrant ForUser(AuthenticatedUser user) =>
        new(user.Id.ToString(), user.Roles, TimeSpan.FromMinutes(options.Value.UserTokenLifetimeMinutes), options.Value.Audience);

    /// <summary>The configured resource with this exact URI, or null.</summary>
    public IdpResourceOptions? FindResource(string uri) =>
        options.Value.Resources.FirstOrDefault(resource => string.Equals(resource.Uri, uri, StringComparison.Ordinal));

    public static TokenGrant ForUserAndResource(AuthenticatedUser user, IdpResourceOptions resource) =>
        new(user.Id.ToString(), user.Roles, TimeSpan.FromMinutes(resource.LifetimeMinutes), resource.Audience, [.. resource.Scopes]);

    public TokenGrant ForClient(string clientId, IReadOnlyCollection<string> roles) =>
        new(clientId, roles, TimeSpan.FromMinutes(options.Value.ClientTokenLifetimeMinutes), options.Value.Audience);
}
