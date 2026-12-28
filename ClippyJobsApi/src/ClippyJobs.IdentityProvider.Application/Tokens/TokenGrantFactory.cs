using Microsoft.Extensions.Options;

namespace ClippyJobs.IdentityProvider.Application.Tokens;

public class TokenGrantFactory(IOptions<IdpTokenOptions> options)
{
    public TokenGrant ForUser(string subject, IReadOnlyCollection<string> roles, TimeSpan lifetime) =>
        new(subject, roles, lifetime, options.Value.Audience);

    public TokenGrant ForClient(string clientId, IReadOnlyCollection<string> roles) =>
        new(clientId, roles, TimeSpan.FromMinutes(options.Value.ClientTokenLifetimeMinutes), options.Value.Audience);
}
