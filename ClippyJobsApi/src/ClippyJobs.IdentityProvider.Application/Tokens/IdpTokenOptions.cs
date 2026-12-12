namespace ClippyJobs.IdentityProvider.Application.Tokens;

public class IdpTokenOptions
{
    public string Audience { get; set; } = "clippyjobs-api";

    public int UserTokenLifetimeMinutes { get; set; } = 60;

    public int ClientTokenLifetimeMinutes { get; set; } = 15;

    /// <summary>Resources a user can ask a token for in the password grant (RFC 8707 <c>resource</c>). None configured: the parameter is refused.</summary>
    public List<IdpResourceOptions> Resources { get; set; } = [];

    public IEnumerable<string> ResourceScopes => Resources.SelectMany(resource => resource.Scopes).Distinct(StringComparer.Ordinal);

    /// <summary>The configuration is checked at start-up; the message names the problem, never a value.</summary>
    public static bool IsValid(IdpTokenOptions options) =>
        options.Resources.All(resource => resource.IsValid())
        && options.Resources.Select(resource => resource.Uri).Distinct(StringComparer.Ordinal).Count() == options.Resources.Count;
}

/// <summary>
/// A resource (the <c>resource</c> parameter must be an absolute URI) mapped to the audience, scopes and lifetime of the token
/// a user gets for it. The roles stay those of the user.
/// </summary>
public class IdpResourceOptions
{
    public string Uri { get; set; } = string.Empty;

    public string Audience { get; set; } = string.Empty;

    public List<string> Scopes { get; set; } = [];

    public int LifetimeMinutes { get; set; }

    public bool IsValid() =>
        System.Uri.TryCreate(Uri, UriKind.Absolute, out _)
        && !string.IsNullOrWhiteSpace(Audience)
        && Scopes.Count > 0 && Scopes.All(scope => !string.IsNullOrWhiteSpace(scope))
        && LifetimeMinutes > 0;
}
