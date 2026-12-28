namespace ClippyJobs.IdentityProvider.Domain.Users;

public interface IUserDirectory
{
    /// <summary>The user with this login and password, or null. An unknown login takes as long as a wrong password.</summary>
    Task<AuthenticatedUser?> AuthenticateAsync(string login, string password, CancellationToken cancellationToken);
}
