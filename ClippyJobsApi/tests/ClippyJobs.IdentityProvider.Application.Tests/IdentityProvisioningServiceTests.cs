using ClippyJobs.IdentityProvider.Application.Provisioning;
using ClippyJobs.IdentityProvider.Domain.Clients;

namespace ClippyJobs.IdentityProvider.Application.Tests;

public class IdentityProvisioningServiceTests
{
    private readonly FakeUserRepository _users = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeClientDirectory _clients = new();

    private IdentityProvisioningService CreateService() => new(_users, _unitOfWork, _clients);

    private static ProvisioningPlan Plan(string[] roles, string passwordHash = "hash") => new(
        [new UserProvisioning("alice", passwordHash, roles)],
        [new Client("svc", "secret", ["Writer"])]);

    [Fact]
    public async Task Creates_the_users_and_clients_of_the_plan_and_saves()
    {
        await CreateService().ProvisionAsync(Plan(["Operator"]), CancellationToken.None);

        var user = Assert.Single(_users.Users);
        Assert.Equal("alice", user.Login);
        Assert.Equal("hash", user.PasswordHash);
        Assert.Equal(["Operator"], user.RoleNames);
        Assert.Equal(["Writer"], _clients.Clients["svc"].Roles);
        Assert.Equal(1, _unitOfWork.SaveCalls);
    }

    [Fact]
    public async Task Updates_the_hash_and_roles_of_an_existing_user()
    {
        var service = CreateService();
        await service.ProvisionAsync(Plan(["Operator", "Reviewer"]), CancellationToken.None);
        var original = _users.Users.Single();

        await service.ProvisionAsync(Plan(["Operator", "Auditor"], "new-hash"), CancellationToken.None);

        Assert.Same(original, _users.Users.Single());
        Assert.Equal("new-hash", original.PasswordHash);
        Assert.Equal(["Auditor", "Operator"], original.RoleNames.Order());
    }

    [Fact]
    public async Task Updates_an_existing_client()
    {
        var service = CreateService();
        await service.ProvisionAsync(Plan(["Operator"]), CancellationToken.None);

        await service.ProvisionAsync(new ProvisioningPlan([], [new Client("svc", "rotated", ["Reader"])]), CancellationToken.None);

        var client = _clients.Clients["svc"];
        Assert.Equal("rotated", client.ClientSecret);
        Assert.Equal(["Reader"], client.Roles);
    }

    [Fact]
    public async Task Running_twice_changes_nothing()
    {
        var service = CreateService();
        var plan = Plan(["Operator", "Reviewer"]);

        await service.ProvisionAsync(plan, CancellationToken.None);
        await service.ProvisionAsync(plan, CancellationToken.None);

        var user = Assert.Single(_users.Users);
        Assert.Equal(["Operator", "Reviewer"], user.RoleNames.Order());
        Assert.Single(_clients.Clients);
    }

    [Fact]
    public async Task Entries_removed_from_the_plan_are_kept()
    {
        var service = CreateService();
        await service.ProvisionAsync(Plan(["Operator"]), CancellationToken.None);

        await service.ProvisionAsync(new ProvisioningPlan([], []), CancellationToken.None);

        Assert.Single(_users.Users);
        Assert.Single(_clients.Clients);
    }
}
