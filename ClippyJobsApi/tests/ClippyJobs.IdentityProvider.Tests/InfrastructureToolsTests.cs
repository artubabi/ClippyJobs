using System.Security.Cryptography;
using ClippyJobs.IdentityProvider.Application.Tools;
using ClippyJobs.IdentityProvider.Domain.Users;
using ClippyJobs.IdentityProvider.Infrastructure;
using ClippyJobs.IdentityProvider.Infrastructure.Persistence;
using ClippyJobs.IdentityProvider.Infrastructure.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ClippyJobs.IdentityProvider.Tests;

public class InfrastructureToolsTests
{
    [Fact]
    public void Rsa_signing_key_generator_yields_a_pkcs8_pem_of_a_2048_bit_rsa_key()
    {
        var pem = new RsaSigningKeyGenerator().GeneratePem();

        var fields = PemEncoding.Find(pem);
        Assert.Equal(string.Join(' ', "PRIVATE", "KEY"), pem[fields.Label]);
        using var rsa = RSA.Create();
        rsa.ImportFromPem(pem);
        Assert.Equal(2048, rsa.KeySize);
    }

    [Fact]
    public void Rsa_signing_key_generator_yields_a_new_key_each_time()
    {
        var generator = new RsaSigningKeyGenerator();

        Assert.NotEqual(generator.GeneratePem(), generator.GeneratePem());
    }

    [Fact]
    public void Tools_registration_provides_the_hasher_and_the_key_generator_without_a_database_or_hosted_service()
    {
        var services = new ServiceCollection().AddIdentityProviderTools();

        using var provider = services.BuildServiceProvider();
        Assert.IsType<IdentityPasswordHasher>(provider.GetRequiredService<IPasswordHasher>());
        Assert.IsType<RsaSigningKeyGenerator>(provider.GetRequiredService<ISigningKeyGenerator>());
        Assert.DoesNotContain(services, descriptor => descriptor.ServiceType == typeof(IdpDbContext) || descriptor.ServiceType == typeof(IHostedService));
    }
}
