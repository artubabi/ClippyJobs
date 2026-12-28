using ClippyJobs.IdentityProvider.Domain.Users;
using Microsoft.AspNetCore.Identity;

namespace ClippyJobs.IdentityProvider.Infrastructure.Users;

public class IdentityUserDirectory(UserManager<IdentityUser<Guid>> users) : IUserDirectory
{
    // Computed once for all requests, so that only the verification below costs time
    private static readonly string DummyHash = new PasswordHasher<IdentityUser<Guid>>().HashPassword(new IdentityUser<Guid>(), Guid.NewGuid().ToString());

    public async Task<AuthenticatedUser?> AuthenticateAsync(string login, string password, CancellationToken cancellationToken)
    {
        var user = await users.FindByNameAsync(login);

        // UserManager verifies nothing for a missing user or hash, and the shorter response would reveal it
        if (user?.PasswordHash is null)
        {
            users.PasswordHasher.VerifyHashedPassword(new IdentityUser<Guid>(), DummyHash, password);
            return null;
        }

        return await users.CheckPasswordAsync(user, password)
            ? new AuthenticatedUser(user.Id, [.. await users.GetRolesAsync(user)])
            : null;
    }
}
