namespace ClippyJobs.IdentityProvider.Domain.Users;

public sealed record AuthenticatedUser(Guid Id, IReadOnlyCollection<string> Roles);
