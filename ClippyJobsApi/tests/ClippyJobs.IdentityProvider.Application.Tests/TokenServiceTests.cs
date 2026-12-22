using System.Security.Claims;
using ClippyJobs.IdentityProvider.Application.Authentication;
using ClippyJobs.IdentityProvider.Application.Clients;
using ClippyJobs.IdentityProvider.Application.Tokens;
using ClippyJobs.IdentityProvider.Domain.Clients;
using ClippyJobs.IdentityProvider.Domain.Users;
using Microsoft.Extensions.Options;

namespace ClippyJobs.IdentityProvider.Application.Tests;

public class TokenServiceTests
{
    private readonly CountingPasswordHasher _hasher = new();
    private readonly FakeUserRepository _users = new();
    private readonly FakeClientDirectory _clients = new();
    private readonly RecordingTokenPrincipalFactory _principals = new();

    private static IdpTokenOptions WithResource() => new()
    {
        Resources = [new IdpResourceOptions { Uri = "http://r.test/x", Audience = "aud-x", Scopes = ["read-x"], LifetimeMinutes = 10 }],
    };

    private TokenService CreateService(IdpTokenOptions? options = null)
    {
        _users.Users.Add(new User("alice", _hasher.Hash("S3cret!"), ["Operator", "Reviewer"]));
        _clients.Clients["svc"] = new Client("svc", "unused", ["Writer"]);
        return new TokenService(
            new UserAuthenticationService(_users, _hasher),
            new ClientTokenService(_clients),
            new TokenExchangeService(new ClientTokenService(_clients), TimeProvider.System),
            new TokenGrantFactory(Options.Create(options ?? new IdpTokenOptions())),
            _principals);
    }

    [Fact]
    public async Task A_password_grant_with_the_right_password_is_granted_with_the_principal_of_the_user_grant()
    {
        var service = CreateService();

        var result = await service.IssueAsync(TokenRequest.ForPassword("alice", "S3cret!"), CancellationToken.None);

        var granted = Assert.IsType<TokenResult.Granted>(result);
        Assert.Same(_principals.Created.Single().Principal, granted.Principal);
        var grant = _principals.Created.Single().Grant;
        Assert.Equal(_users.Users.Single().Id.ToString(), grant.Subject);
        Assert.Equal(["Operator", "Reviewer"], grant.Roles.Order());
        Assert.Equal(TimeSpan.FromMinutes(60), grant.Lifetime);
    }

    [Fact]
    public async Task A_password_grant_with_a_configured_resource_has_its_audience_scopes_and_lifetime_and_the_roles_of_the_user()
    {
        var service = CreateService(WithResource());

        var result = await service.IssueAsync(TokenRequest.ForPassword("alice", "S3cret!", "http://r.test/x"), CancellationToken.None);

        Assert.IsType<TokenResult.Granted>(result);
        var grant = _principals.Created.Single().Grant;
        Assert.Equal("aud-x", grant.Audience);
        Assert.Equal(["read-x"], grant.Scopes);
        Assert.Equal(TimeSpan.FromMinutes(10), grant.Lifetime);
        Assert.Equal(["Operator", "Reviewer"], grant.Roles.Order());
        Assert.Null(grant.Actor);
    }

    [Theory]
    [InlineData("http://r.test/y")]
    [InlineData("HTTP://R.TEST/X")]
    [InlineData("")]
    public async Task A_password_grant_with_an_unknown_resource_is_an_invalid_grant(string resource)
    {
        var service = CreateService(WithResource());

        var result = await service.IssueAsync(TokenRequest.ForPassword("alice", "S3cret!", resource), CancellationToken.None);

        Assert.IsType<TokenResult.InvalidGrant>(result);
        Assert.Empty(_principals.Created);
    }

    [Fact]
    public async Task A_resource_is_refused_when_none_is_configured()
    {
        var service = CreateService();

        var result = await service.IssueAsync(TokenRequest.ForPassword("alice", "S3cret!", "http://r.test/x"), CancellationToken.None);

        Assert.IsType<TokenResult.InvalidGrant>(result);
    }

    [Fact]
    public async Task A_wrong_password_with_a_resource_is_an_invalid_grant()
    {
        var service = CreateService(WithResource());

        var result = await service.IssueAsync(TokenRequest.ForPassword("alice", "wrong", "http://r.test/x"), CancellationToken.None);

        Assert.IsType<TokenResult.InvalidGrant>(result);
        Assert.Empty(_principals.Created);
    }

    [Fact]
    public async Task A_password_grant_with_a_wrong_password_is_an_invalid_grant()
    {
        var service = CreateService();

        var result = await service.IssueAsync(TokenRequest.ForPassword("alice", "wrong"), CancellationToken.None);

        Assert.IsType<TokenResult.InvalidGrant>(result);
        Assert.Empty(_principals.Created);
    }

    [Fact]
    public async Task A_password_grant_for_an_unknown_login_is_an_invalid_grant_and_still_verifies_the_dummy_hash()
    {
        var service = CreateService();
        var before = _hasher.VerifyCalls;

        var result = await service.IssueAsync(TokenRequest.ForPassword("nobody", "S3cret!"), CancellationToken.None);

        Assert.IsType<TokenResult.InvalidGrant>(result);
        Assert.Equal(1, _hasher.VerifyCalls - before);
        Assert.Empty(_principals.Created);
    }

    [Fact]
    public async Task A_client_credentials_grant_is_granted_with_the_principal_of_the_client_grant()
    {
        var service = CreateService();

        var result = await service.IssueAsync(TokenRequest.ForClientCredentials("svc"), CancellationToken.None);

        var granted = Assert.IsType<TokenResult.Granted>(result);
        Assert.Same(_principals.Created.Single().Principal, granted.Principal);
        var grant = _principals.Created.Single().Grant;
        Assert.Equal("svc", grant.Subject);
        Assert.Equal(["Writer"], grant.Roles);
        Assert.Equal(TimeSpan.FromMinutes(15), grant.Lifetime);
    }

    [Fact]
    public async Task An_unsupported_grant_type_throws()
    {
        var service = CreateService();
        var request = new TokenRequest((TokenGrantType)42, null, null, null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.IssueAsync(request, CancellationToken.None));
    }

    [Fact]
    public void A_password_request_never_prints_the_password()
    {
        var password = $"pw-{Guid.NewGuid():N}";

        var text = TokenRequest.ForPassword("alice", password).ToString();

        Assert.DoesNotContain(password, text, StringComparison.Ordinal);
        Assert.Contains("alice", text, StringComparison.Ordinal);
    }

    private sealed class RecordingTokenPrincipalFactory : ITokenPrincipalFactory
    {
        public List<(TokenGrant Grant, ClaimsPrincipal Principal)> Created { get; } = [];

        public ClaimsPrincipal Create(TokenGrant grant)
        {
            var principal = new ClaimsPrincipal(new ClaimsIdentity());
            Created.Add((grant, principal));
            return principal;
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task A_token_exchange_without_a_client_is_an_invalid_grant(string? clientId)
    {
        var service = CreateService();
        var subject = new SubjectToken("user-1", ["Operator"], ["aud-a"], DateTimeOffset.UtcNow.AddHours(1), null);

        var result = await service.IssueAsync(new TokenRequest(TokenGrantType.TokenExchange, null, null, clientId, subject), CancellationToken.None);

        Assert.IsType<TokenResult.InvalidGrant>(result);
    }

    [Fact]
    public async Task A_token_exchange_is_granted_with_the_grant_of_the_rule_and_an_invalid_exchange_is_an_invalid_grant()
    {
        var service = CreateService();
        _clients.Clients["first"] = new Client("first", "unused", [], [new ExchangeRule("aud-a", "aud-b", ["read-b"], TimeSpan.FromMinutes(10))]);
        var subject = new SubjectToken("user-1", ["Operator"], ["aud-a"], DateTimeOffset.UtcNow.AddHours(1), null);

        var granted = await service.IssueAsync(TokenRequest.ForTokenExchange("first", subject, "aud-b", []), CancellationToken.None);
        var refused = await service.IssueAsync(TokenRequest.ForTokenExchange("first", subject with { Audiences = ["aud-x"] }, "aud-b", []), CancellationToken.None);

        Assert.IsType<TokenResult.Granted>(granted);
        var grant = _principals.Created.Single().Grant;
        Assert.Equal(("user-1", "aud-b", "first"), (grant.Subject, grant.Audience, grant.Actor));
        Assert.IsType<TokenResult.InvalidGrant>(refused);
    }
}
