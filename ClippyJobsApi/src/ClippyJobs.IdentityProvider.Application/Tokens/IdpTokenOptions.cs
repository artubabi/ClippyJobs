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
        // OpenIddict compares resources as Uri objects (scheme and host without case), so two spellings of one URI are one resource
        && options.Resources.Select(resource => new Uri(resource.Uri)).Distinct().Count() == options.Resources.Count;
}

/// <summary>
/// A resource (the <c>resource</c> parameter must be an absolute URI without a fragment) mapped to the audience, scopes and lifetime of the token
/// a user gets for it. The roles stay those of the user.
/// </summary>
public class IdpResourceOptions
{
    public string Uri { get; set; } = string.Empty;

    public string Audience { get; set; } = string.Empty;

    public List<string> Scopes { get; set; } = [];

    public int LifetimeMinutes { get; set; }

    public bool IsValid() =>
        // RFC 8707: an absolute URI without a fragment. An http(s) URI without user information is all the demo needs.
        System.Uri.TryCreate(Uri, UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https"
        && uri.Fragment.Length == 0
        && uri.UserInfo.Length == 0
        && !string.IsNullOrWhiteSpace(Audience)
        && Scopes.Count > 0 && Scopes.All(scope => scope.Length > 0 && !scope.Any(char.IsWhiteSpace))
        && LifetimeMinutes > 0;
}
