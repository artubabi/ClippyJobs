using ClippyJobs.IdentityProvider.Application.Provisioning;
using ClippyJobs.IdentityProvider.Domain.Clients;

namespace ClippyJobs.IdentityProvider.Application.Tests;

public class IdentityProvisioningServiceTests
{
    private readonly FakeClientDirectory _clients = new();

    private IdentityProvisioningService CreateService() => new(_clients);

    private static ProvisioningPlan Plan(string secret, string role) => new([new Client("svc", secret, [role])]);

    [Fact]
    public async Task Creates_the_clients_of_the_plan()
    {
        await CreateService().ProvisionAsync(Plan("secret", "Writer"), CancellationToken.None);

        Assert.Equal(["Writer"], _clients.Clients["svc"].Roles);
    }

    [Fact]
    public async Task Creates_a_public_client_with_its_redirect_addresses()
    {
        var callback = new Uri("https://app.test/auth/callback");

        await CreateService().ProvisionAsync(new ProvisioningPlan([Client.Public("app", [callback])]), CancellationToken.None);

        Assert.True(_clients.Clients["app"].IsPublic);
        Assert.Equal([callback], _clients.Clients["app"].RedirectUris);
    }

    [Fact]
    public async Task Updates_an_existing_client()
    {
        var service = CreateService();
        await service.ProvisionAsync(Plan("secret", "Writer"), CancellationToken.None);

        await service.ProvisionAsync(Plan("rotated", "Reader"), CancellationToken.None);

        var client = _clients.Clients["svc"];
        Assert.Equal("rotated", client.ClientSecret);
        Assert.Equal(["Reader"], client.Roles);
    }

    [Fact]
    public async Task Running_twice_changes_nothing()
    {
        var service = CreateService();

        await service.ProvisionAsync(Plan("secret", "Writer"), CancellationToken.None);
        await service.ProvisionAsync(Plan("secret", "Writer"), CancellationToken.None);

        Assert.Single(_clients.Clients);
    }

    [Fact]
    public async Task Clients_removed_from_the_plan_are_kept()
    {
        var service = CreateService();
        await service.ProvisionAsync(Plan("secret", "Writer"), CancellationToken.None);

        await service.ProvisionAsync(new ProvisioningPlan([]), CancellationToken.None);

        Assert.Single(_clients.Clients);
    }
}
