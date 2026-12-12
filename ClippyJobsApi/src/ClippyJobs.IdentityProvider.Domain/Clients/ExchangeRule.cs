namespace ClippyJobs.IdentityProvider.Domain.Clients;

/// <summary>
/// What one client may do with the token exchange grant: take a subject token that was issued for <see cref="SubjectAudience"/> and get a token
/// for <see cref="Audience"/> with at most <see cref="Scopes"/>, valid for at most <see cref="Lifetime"/> (and never longer than the subject token).
/// <see cref="SubjectActor"/> is the client that must have delegated the subject token (its <c>act</c> claim); <c>null</c> means the subject token
/// must be a direct one, so a token is only ever exchanged by the client a rule names and never by the client that made it.
/// </summary>
public sealed record ExchangeRule(string SubjectAudience, string Audience, IReadOnlyCollection<string> Scopes, TimeSpan Lifetime, string? SubjectActor = null);
