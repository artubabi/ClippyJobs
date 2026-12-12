namespace ClippyJobs.IdentityProvider.Application.Tokens;

/// <summary>What a token is issued for. <paramref name="Actor"/> is the client that acted for the subject (token exchange), <c>null</c> otherwise.</summary>
public sealed record TokenGrant(
    string Subject,
    IReadOnlyCollection<string> Roles,
    TimeSpan Lifetime,
    string Audience,
    IReadOnlyCollection<string>? Scopes = null,
    string? Actor = null);
