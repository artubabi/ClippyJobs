namespace ClippyJobs.IdentityProvider.Application.Tokens;

/// <summary>The claims of a subject token that the host has already validated (signature, issuer, lifetime): what the exchange rules look at. <paramref name="Actor"/> is the client in its <c>act</c> claim, if any.</summary>
public sealed record SubjectToken(
    string Subject,
    IReadOnlyCollection<string> Roles,
    IReadOnlyCollection<string> Audiences,
    DateTimeOffset ExpiresAt,
    string? Actor);
