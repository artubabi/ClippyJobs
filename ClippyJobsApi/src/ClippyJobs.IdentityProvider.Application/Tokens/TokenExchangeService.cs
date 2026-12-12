using ClippyJobs.IdentityProvider.Application.Clients;

namespace ClippyJobs.IdentityProvider.Application.Tokens;

/// <summary>
/// Token exchange (RFC 8693): a client trades a validated subject token for a token with another audience. The rules are the client's configuration
/// (<see cref="ClippyJobs.IdentityProvider.Domain.Clients.ExchangeRule"/>); the service only applies them and never widens what the subject token had.
/// </summary>
public class TokenExchangeService(ClientTokenService clients, TimeProvider clock)
{
    public async Task<TokenGrant?> ExchangeAsync(
        string clientId,
        SubjectToken subject,
        string? audience,
        IReadOnlyCollection<string> requestedScopes,
        CancellationToken cancellationToken)
    {
        var rules = await clients.GetExchangeRulesAsync(clientId, cancellationToken);
        var rule = rules.FirstOrDefault(candidate =>
            (audience is null || string.Equals(candidate.Audience, audience, StringComparison.Ordinal))
            && subject.Audiences.Contains(candidate.SubjectAudience, StringComparer.Ordinal)
            && string.Equals(candidate.SubjectActor, subject.Actor, StringComparison.Ordinal));
        if (rule is null)
        {
            return null;
        }

        // The scopes of the new token belong to its own audience, so the rule bounds them, not the scopes of the subject token
        IReadOnlyCollection<string> scopes = requestedScopes.Count == 0 ? [.. rule.Scopes] : requestedScopes;
        if (!scopes.All(scope => rule.Scopes.Contains(scope, StringComparer.Ordinal)))
        {
            return null;
        }

        var remaining = subject.ExpiresAt - clock.GetUtcNow();
        if (remaining <= TimeSpan.Zero)
        {
            return null;
        }

        var lifetime = remaining < rule.Lifetime ? remaining : rule.Lifetime;
        return new TokenGrant(subject.Subject, subject.Roles, lifetime, rule.Audience, scopes, clientId);
    }
}
