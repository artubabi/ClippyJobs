using ClippyJobs.IdentityProvider.Application.Authentication;
using ClippyJobs.IdentityProvider.Domain.Users;

namespace ClippyJobs.IdentityProvider.Application.Tests;

public class UserAuthenticationServiceTests
{
    private readonly CountingPasswordHasher _hasher = new();
    private readonly FakeUserRepository _users = new();

    private UserAuthenticationService CreateService()
    {
        _users.Users.Add(new User("alice", _hasher.Hash("S3cret!"), ["Operator"]));
        return new UserAuthenticationService(_users, _hasher);
    }

    [Fact]
    public async Task The_right_password_returns_the_user()
    {
        var service = CreateService();

        var user = await service.AuthenticateAsync("alice", "S3cret!", CancellationToken.None);

        Assert.Same(_users.Users.Single(), user);
    }

    [Fact]
    public async Task A_wrong_password_returns_nothing()
    {
        var service = CreateService();

        Assert.Null(await service.AuthenticateAsync("alice", "wrong", CancellationToken.None));
    }

    [Fact]
    public async Task An_unknown_login_returns_nothing()
    {
        var service = CreateService();

        Assert.Null(await service.AuthenticateAsync("nobody", "S3cret!", CancellationToken.None));
    }

    [Fact]
    public async Task An_unknown_login_still_verifies_against_a_dummy_hash_so_the_work_is_the_same()
    {
        var service = CreateService();
        var before = _hasher.VerifyCalls;

        await service.AuthenticateAsync("nobody", "anything", CancellationToken.None);
        var unknownVerifications = _hasher.VerifyCalls - before;
        before = _hasher.VerifyCalls;
        await service.AuthenticateAsync("alice", "anything", CancellationToken.None);
        var knownVerifications = _hasher.VerifyCalls - before;

        Assert.Equal(1, unknownVerifications);
        Assert.Equal(knownVerifications, unknownVerifications);
    }

    [Fact]
    public async Task The_dummy_hash_never_matches_a_password()
    {
        var service = CreateService();

        Assert.Null(await service.AuthenticateAsync("nobody", string.Empty, CancellationToken.None));
    }
}
