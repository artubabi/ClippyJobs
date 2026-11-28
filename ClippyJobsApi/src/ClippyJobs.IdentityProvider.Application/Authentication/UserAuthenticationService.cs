using ClippyJobs.IdentityProvider.Domain.Users;

namespace ClippyJobs.IdentityProvider.Application.Authentication;

public class UserAuthenticationService(IUserRepository users, IPasswordHasher passwordHasher)
{
    private readonly string _dummyHash = passwordHasher.Hash(Guid.NewGuid().ToString());

    public async Task<User?> AuthenticateAsync(string login, string password, CancellationToken cancellationToken)
    {
        var user = await users.GetByLoginAsync(login, cancellationToken);
        if (user is null)
        {
            passwordHasher.Verify(_dummyHash, password);
            return null;
        }

        return user.VerifyPassword(password, passwordHasher) ? user : null;
    }
}
