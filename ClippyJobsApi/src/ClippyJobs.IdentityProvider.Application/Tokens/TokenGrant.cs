namespace ClippyJobs.IdentityProvider.Application.Tokens;

public sealed record TokenGrant(string Subject, IReadOnlyCollection<string> Roles, TimeSpan Lifetime, string Audience);
