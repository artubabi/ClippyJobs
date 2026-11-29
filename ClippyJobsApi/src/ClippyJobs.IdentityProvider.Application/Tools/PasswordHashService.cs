using ClippyJobs.IdentityProvider.Domain.Users;

namespace ClippyJobs.IdentityProvider.Application.Tools;

public class PasswordHashService(IPasswordHasher passwordHasher)
{
    public string Hash(string password) => passwordHasher.Hash(password);
}
