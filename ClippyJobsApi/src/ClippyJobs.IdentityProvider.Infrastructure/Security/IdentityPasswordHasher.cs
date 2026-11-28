using Microsoft.AspNetCore.Identity;

namespace ClippyJobs.IdentityProvider.Infrastructure.Security;

public class IdentityPasswordHasher : Domain.Users.IPasswordHasher
{
    private static readonly object NoUser = new();

    private readonly PasswordHasher<object> _hasher = new();

    public string Hash(string password) => _hasher.HashPassword(NoUser, password);

    public bool Verify(string hash, string password) =>
        _hasher.VerifyHashedPassword(NoUser, hash, password) != PasswordVerificationResult.Failed;
}
