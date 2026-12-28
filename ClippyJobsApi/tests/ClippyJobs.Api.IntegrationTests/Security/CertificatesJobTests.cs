using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Images;

namespace ClippyJobs.Api.IntegrationTests.Security;

/// <summary>Task 38 (arc42 7.1): the one-off job that creates the local certificate authority and the certificates, run in its real image.</summary>
public sealed class CertificatesJobTests : IAsyncLifetime
{
    private const string Job = "create-certificates";
    private const string ForEachService = "for s in app api idp agent mcp; do ";

    private readonly IFutureDockerImage _image = new ImageFromDockerfileBuilder().WithDockerfileDirectory(RepositoryRoot.Directory("certificates")).Build();
    private IContainer _container = null!;

    public async Task InitializeAsync()
    {
        await _image.CreateAsync();
        _container = new ContainerBuilder(_image).WithEntrypoint("sleep").WithCommand("600").Build();
        await _container.StartAsync();
    }

    public async Task DisposeAsync()
    {
        await _container.DisposeAsync();
        await _image.DisposeAsync();
    }

    private async Task<string> RunAsync(string script)
    {
        var result = await _container.ExecAsync(["sh", "-c", script]);
        Assert.True(result.ExitCode == 0, $"{script}: {result.Stdout}{result.Stderr}");
        return result.Stdout.Trim();
    }

    private Task<string> FingerprintsAsync() => RunAsync("cat /certs/*/* | sha256sum");

    [Fact]
    public async Task The_first_run_creates_trusted_certificates_and_leaves_no_key_of_the_authority()
    {
        Assert.Contains("Certificates created", await RunAsync(Job), StringComparison.Ordinal);

        await RunAsync(ForEachService + "openssl verify -CAfile /certs/$s/ca.crt /certs/$s/tls.crt || exit 1; cmp /certs/app/ca.crt /certs/$s/ca.crt || exit 1; done");
        await RunAsync("for s in app api idp; do openssl x509 -noout -checkhost localhost -in /certs/$s/tls.crt | grep -q 'does match' || exit 1; openssl x509 -noout -checkip 127.0.0.1 -in /certs/$s/tls.crt | grep -q 'does match' || exit 1; done");
        await RunAsync("for s in api idp agent mcp; do openssl x509 -noout -checkhost $s -in /certs/$s/tls.crt | grep -q 'does match' || exit 1; done");
        // Only the service's own key is stored, and no key on the disk belongs to the authority
        Assert.Equal("ca.crt tls.crt tls.key", await RunAsync("ls /certs/* | grep -v : | sort -u | xargs"));
        Assert.Equal(string.Empty, await RunAsync("ca=$(openssl x509 -pubkey -noout -in /certs/app/ca.crt); for k in $(find / -xdev -name '*.key'); do [ \"$(openssl pkey -pubout -in $k)\" = \"$ca\" ] && echo $k; done; true"));
    }

    [Fact]
    public async Task Only_the_user_of_a_service_can_read_its_key()
    {
        await RunAsync(Job);

        Assert.Equal("400 0,400 1654,400 1654,400 10001,400 1654", await RunAsync(ForEachService + "stat -c '%a %u' /certs/$s/tls.key; done | paste -sd,"));
    }

    [Fact]
    public async Task A_second_run_keeps_the_certificates()
    {
        await RunAsync(Job);
        var before = await FingerprintsAsync();

        Assert.Contains("Certificates kept", await RunAsync(Job), StringComparison.Ordinal);
        Assert.Equal(before, await FingerprintsAsync());
    }

    [Theory]
    [InlineData("rm /certs/mcp/tls.crt")]
    [InlineData("cp /certs/api/tls.key /certs/idp/tls.key")]
    [InlineData("rm -r /certs/agent/*")]
    public async Task Missing_or_mixed_up_files_are_replaced_as_a_whole(string damage)
    {
        await RunAsync(Job);
        await RunAsync(damage);

        Assert.Contains("Certificates created", await RunAsync(Job), StringComparison.Ordinal);
        Assert.Contains("Certificates kept", await RunAsync(Job), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_certificate_that_expires_soon_is_replaced()
    {
        await RunAsync($"CERTIFICATE_DAYS=20 {Job}");

        Assert.Contains("Certificates created", await RunAsync(Job), StringComparison.Ordinal);
    }
}
