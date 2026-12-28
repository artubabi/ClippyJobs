namespace ClippyJobs.IdentityProvider.Application.Sessions;

/// <summary>A user who has entered the right password. <paramref name="ExpiresAt"/> is fixed then and never moves.</summary>
public sealed record UserSession(string Subject, IReadOnlyCollection<string> Roles, DateTimeOffset ExpiresAt);
