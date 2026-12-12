using ClippyJobs.IdentityProvider.Application.Provisioning;
using ClippyJobs.IdentityProvider.Domain.Clients;

namespace ClippyJobs.IdentityProvider.Infrastructure.Provisioning;

public class IdpOptions
{
    public string Issuer { get; set; } = string.Empty;

    public string SigningKeyPem { get; set; } = string.Empty;

    public List<IdpUserOptions> Users { get; set; } = [];

    public List<IdpClientOptions> Clients { get; set; } = [];

    public IEnumerable<string> ExchangeScopes => Clients.SelectMany(client => client.Exchange).SelectMany(rule => rule.Scopes).Distinct(StringComparer.Ordinal);

    public IEnumerable<string> ExchangeAudiences => Clients.SelectMany(client => client.Exchange).Select(rule => rule.Audience).Distinct(StringComparer.Ordinal);

    public ProvisioningPlan ToPlan() => new(
        [.. Users.Select(user => new UserProvisioning(user.Login, user.PasswordHash, user.Roles))],
        [.. Clients.Select(client => new Client(client.ClientId, client.ClientSecret, client.Roles, [.. client.Exchange.Select(rule => rule.ToRule())]))]);
}

public class IdpUserOptions
{
    public string Login { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    public List<string> Roles { get; set; } = [];
}

public class IdpClientOptions
{
    public string ClientId { get; set; } = string.Empty;

    public string ClientSecret { get; set; } = string.Empty;

    public List<string> Roles { get; set; } = [];

    public List<IdpExchangeOptions> Exchange { get; set; } = [];
}

/// <summary>One token exchange rule of a client (see <see cref="ExchangeRule"/>). A rule without a subject audience, audience, scope or a positive lifetime is a configuration error.</summary>
public class IdpExchangeOptions
{
    public string SubjectAudience { get; set; } = string.Empty;

    public string Audience { get; set; } = string.Empty;

    public List<string> Scopes { get; set; } = [];

    public int LifetimeMinutes { get; set; }

    public string? SubjectActor { get; set; }

    public ExchangeRule ToRule()
    {
        if (string.IsNullOrWhiteSpace(SubjectAudience) || string.IsNullOrWhiteSpace(Audience) || Scopes.Count == 0 || Scopes.Any(string.IsNullOrWhiteSpace) || LifetimeMinutes <= 0)
        {
            throw new InvalidOperationException("A token exchange rule needs a subject audience, an audience, at least one scope and a positive lifetime.");
        }

        return new ExchangeRule(SubjectAudience, Audience, [.. Scopes], TimeSpan.FromMinutes(LifetimeMinutes), string.IsNullOrWhiteSpace(SubjectActor) ? null : SubjectActor);
    }
}
