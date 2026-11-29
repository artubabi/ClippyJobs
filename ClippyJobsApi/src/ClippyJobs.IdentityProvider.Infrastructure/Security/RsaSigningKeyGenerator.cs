using System.Security.Cryptography;
using ClippyJobs.IdentityProvider.Application.Tools;

namespace ClippyJobs.IdentityProvider.Infrastructure.Security;

public class RsaSigningKeyGenerator : ISigningKeyGenerator
{
    private const int KeySizeInBits = 2048;

    public string GeneratePem()
    {
        using var rsa = RSA.Create(KeySizeInBits);
        return rsa.ExportPkcs8PrivateKeyPem();
    }
}
