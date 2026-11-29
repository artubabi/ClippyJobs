using System.Security.Cryptography;
using ClippyJobs.IdentityProvider.Application.Tools;

namespace ClippyJobs.IdentityProvider.Application.Tests;

public class ToolServiceTests
{
    [Fact]
    public void The_password_hash_service_returns_a_hash_that_verifies_the_password()
    {
        var hasher = new CountingPasswordHasher();

        var hash = new PasswordHashService(hasher).Hash("S3cret!");

        Assert.True(hasher.Verify(hash, "S3cret!"));
        Assert.False(hasher.Verify(hash, "other"));
    }

    [Fact]
    public void The_signing_key_service_returns_the_pem_on_one_line_with_escaped_line_breaks()
    {
        var generator = new FixedSigningKeyGenerator("first\nsecond\r\nthird");

        var value = new SigningKeyService(generator).GenerateConfigurationValue();

        Assert.Equal("first\\nsecond\\nthird", value);
    }

    [Fact]
    public void The_signing_key_value_can_be_loaded_as_an_rsa_signing_key()
    {
        using var source = RSA.Create(2048);
        var generator = new FixedSigningKeyGenerator(source.ExportPkcs8PrivateKeyPem());

        var value = new SigningKeyService(generator).GenerateConfigurationValue();

        Assert.DoesNotContain('\n', value);
        using var loaded = RSA.Create();
        loaded.ImportFromPem(value.Replace("\\n", "\n", StringComparison.Ordinal));
        Assert.Equal(source.ExportSubjectPublicKeyInfo(), loaded.ExportSubjectPublicKeyInfo());
    }

    private sealed class FixedSigningKeyGenerator(string pem) : ISigningKeyGenerator
    {
        public string GeneratePem() => pem;
    }
}
