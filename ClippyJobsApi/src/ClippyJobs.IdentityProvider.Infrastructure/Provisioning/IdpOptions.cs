using ClippyJobs.IdentityProvider.Application.Provisioning;
using ClippyJobs.IdentityProvider.Domain.Clients;

namespace ClippyJobs.IdentityProvider.Infrastructure.Provisioning;

public class IdpOptions
{
    public string Issuer { get; set; } = string.Empty;

    public string SigningKeyPem { get; set; } = string.Empty;

    public List<IdpClientOptions> Clients { get; set; } = [];

    public IEnumerable<string> ExchangeScopes => Clients.SelectMany(client => client.Exchange).SelectMany(rule => rule.Scopes).Distinct(StringComparer.Ordinal);

    public IEnumerable<string> ExchangeAudiences => Clients.SelectMany(client => client.Exchange).Select(rule => rule.Audience).Distinct(StringComparer.Ordinal);

    public ProvisioningPlan ToPlan() => new([.. Clients.Select(client => client.ToClient())]);
}

/// <summary>A client with a secret, or a public one that signs users in from the browser. A mix of both is a configuration error.</summary>
public class IdpClientOptions
{
    public string ClientId { get; set; } = string.Empty;

    public string ClientSecret { get; set; } = string.Empty;

    public List<string> Roles { get; set; } = [];

    public List<IdpExchangeOptions> Exchange { get; set; } = [];

    /// <summary>The client runs in the browser: no secret, but the addresses that may receive a code (compared as exact text).</summary>
    public bool Public { get; set; }

    public List<string> RedirectUris { get; set; } = [];

    public Client ToClient()
    {
        if (!Public)
        {
            return !string.IsNullOrWhiteSpace(ClientSecret) && RedirectUris.Count == 0
                ? new Client(ClientId, ClientSecret, Roles, [.. Exchange.Select(rule => rule.ToRule())])
                : throw new InvalidOperationException($"The client '{ClientId}' needs a secret and no redirect address, because it is not public.");
        }

        if (ClientSecret.Length > 0 || Roles.Count > 0 || Exchange.Count > 0 || RedirectUris.Count == 0 || !RedirectUris.All(IsRedirectUri))
        {
            throw new InvalidOperationException($"The public client '{ClientId}' needs at least one absolute http(s) redirect address without a fragment, and no secret, role or exchange rule.");
        }

        return Client.Public(ClientId, [.. RedirectUris.Select(uri => new Uri(uri))]);
    }

    private static bool IsRedirectUri(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is ("http" or "https") && uri.Fragment.Length == 0;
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
