using System.Security.Cryptography;
using ClippyJobs.IdentityProvider.Infrastructure.Users;
using Microsoft.AspNetCore.Identity;

namespace ClippyJobs.IdentityProvider.Api;

public static class IdpCommands
{
    public static bool TryRun(string[] args)
    {
        switch (args)
        {
            case ["hash", var password]:
                Console.WriteLine(new PasswordHasher<IdpUser>().HashPassword(new IdpUser("hash", string.Empty, []), password));
                return true;
            case ["generate-key"]:
                using (var rsa = RSA.Create(2048))
                {
                    Console.WriteLine(rsa.ExportPkcs8PrivateKeyPem().ReplaceLineEndings("\\n"));
                }

                return true;
            default:
                return false;
        }
    }
}
