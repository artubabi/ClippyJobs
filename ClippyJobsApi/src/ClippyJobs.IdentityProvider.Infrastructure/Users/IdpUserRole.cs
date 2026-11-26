namespace ClippyJobs.IdentityProvider.Infrastructure.Users;

public class IdpUserRole(Guid userId, string role)
{
    public Guid UserId { get; private set; } = userId;

    public string Role { get; private set; } = role;
}
