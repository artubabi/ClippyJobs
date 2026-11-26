using ClippyJobs.IdentityProvider.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.IdentityProvider.Infrastructure.Users;

public class UserCredentialValidator(IdpDbContext dbContext, IPasswordHasher<IdpUser> passwordHasher)
{
    private static readonly IdpUser UnknownUser = new("unknown", string.Empty, []);

    private readonly string _dummyHash = passwordHasher.HashPassword(UnknownUser, Guid.NewGuid().ToString());

    public async Task<IdpUser?> ValidateAsync(string login, string password, CancellationToken cancellationToken)
    {
        var user = await dbContext.Users.Include(u => u.Roles).SingleOrDefaultAsync(u => u.Login == login, cancellationToken);

        var result = passwordHasher.VerifyHashedPassword(user ?? UnknownUser, user?.PasswordHash ?? _dummyHash, password);

        return user is not null && result != PasswordVerificationResult.Failed ? user : null;
    }
}
