using ClippyJobs.IdentityProvider.Domain.Users;
using Microsoft.Extensions.Options;

namespace ClippyJobs.IdentityProvider.Application.Tokens;

public class TokenGrantFactory(IOptions<IdpTokenOptions> options)
{
    public TokenGrant ForUser(User user) =>
        new(user.Id.ToString(), user.RoleNames, TimeSpan.FromMinutes(options.Value.UserTokenLifetimeMinutes), options.Value.Audience);

    public TokenGrant ForClient(string clientId, IReadOnlyCollection<string> roles) =>
        new(clientId, roles, TimeSpan.FromMinutes(options.Value.ClientTokenLifetimeMinutes), options.Value.Audience);
}
