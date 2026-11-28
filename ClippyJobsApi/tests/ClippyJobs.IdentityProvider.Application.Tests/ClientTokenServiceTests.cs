using ClippyJobs.IdentityProvider.Application.Clients;
using ClippyJobs.IdentityProvider.Domain.Clients;

namespace ClippyJobs.IdentityProvider.Application.Tests;

public class ClientTokenServiceTests
{
    [Fact]
    public async Task Returns_the_roles_of_a_known_client()
    {
        var directory = new FakeClientDirectory();
        await directory.UpsertAsync(new Client("svc", "secret", ["Writer"]), CancellationToken.None);

        var roles = await new ClientTokenService(directory).GetRolesAsync("svc", CancellationToken.None);

        Assert.Equal(["Writer"], roles);
    }

    [Fact]
    public async Task Returns_no_roles_for_an_unknown_client()
    {
        var roles = await new ClientTokenService(new FakeClientDirectory()).GetRolesAsync("nobody", CancellationToken.None);

        Assert.Empty(roles);
    }
}
