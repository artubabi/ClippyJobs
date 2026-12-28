using System.Security.Claims;
using ClippyJobs.IdentityProvider.Application.Sessions;
using ClippyJobs.IdentityProvider.Application.Tokens;
using ClippyJobs.IdentityProvider.Domain.Users;
using Microsoft.Extensions.Options;

namespace ClippyJobs.IdentityProvider.Application.Tests;

public class UserSessionServiceTests
{
    private readonly FakeUserDirectory _users = new();
    private readonly RecordingTokenPrincipalFactory _principals = new();
    private readonly ManualClock _clock = new();

    private UserSessionService CreateService(IdpTokenOptions? tokenOptions = null)
    {
        _users.Users[("alice", "S3cret!")] = new AuthenticatedUser(Guid.NewGuid(), ["Operator", "Reviewer"]);
        var options = Options.Create(tokenOptions ?? new IdpTokenOptions());
        return new UserSessionService(_users, new TokenGrantFactory(options), _principals, options, _clock);
    }

    [Fact]
    public async Task The_right_password_starts_a_session_of_sixty_minutes_with_the_id_and_the_roles_of_the_user()
    {
        var session = await CreateService().SignInAsync("alice", "S3cret!", CancellationToken.None);

        Assert.Equal(_users.Users.Values.Single().Id.ToString(), session!.Subject);
        Assert.Equal(["Operator", "Reviewer"], session.Roles.Order());
        Assert.Equal(_clock.Now.AddMinutes(60), session.ExpiresAt);
    }

    [Fact]
    public async Task The_length_of_a_session_comes_from_the_options()
    {
        var session = await CreateService(new IdpTokenOptions { UserTokenLifetimeMinutes = 5 }).SignInAsync("alice", "S3cret!", CancellationToken.None);

        Assert.Equal(_clock.Now.AddMinutes(5), session!.ExpiresAt);
    }

    [Theory]
    [InlineData("alice", "wrong")]
    [InlineData("nobody", "S3cret!")]
    public async Task Wrong_credentials_start_no_session(string login, string password)
    {
        Assert.Null(await CreateService().SignInAsync(login, password, CancellationToken.None));
    }

    [Theory]
    [InlineData(0, 60)]
    [InlineData(20, 40)]
    [InlineData(59, 1)]
    public async Task A_token_lives_for_the_rest_of_the_session(int minutesLater, int expectedMinutes)
    {
        var service = CreateService(new IdpTokenOptions { Audience = "aud-x" });
        var session = await service.SignInAsync("alice", "S3cret!", CancellationToken.None);
        _clock.Now += TimeSpan.FromMinutes(minutesLater);

        var principal = service.Authorize(session!);

        var (grant, created) = _principals.Created.Single();
        Assert.Same(created, principal);
        Assert.Equal((session!.Subject, "aud-x", TimeSpan.FromMinutes(expectedMinutes)), (grant.Subject, grant.Audience, grant.Lifetime));
        Assert.Equal(session.Roles, grant.Roles);
        Assert.Null(grant.Actor);
        Assert.Null(grant.Scopes);
    }

    [Theory]
    [InlineData(3600)]
    [InlineData(3599.5)]
    [InlineData(4000)]
    public async Task A_session_that_has_ended_gets_no_token(double secondsLater)
    {
        var service = CreateService();
        var session = await service.SignInAsync("alice", "S3cret!", CancellationToken.None);
        _clock.Now += TimeSpan.FromSeconds(secondsLater);

        Assert.Null(service.Authorize(session!));
        Assert.Empty(_principals.Created);
    }

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
