using ClippyJobs.IdentityProvider.Application.Clients;
using ClippyJobs.IdentityProvider.Application.Tokens;
using ClippyJobs.IdentityProvider.Domain.Clients;
using Microsoft.Extensions.Options;

namespace ClippyJobs.IdentityProvider.Application.Tests;

public class TokenServiceTests
{
    private readonly FakeClientDirectory _clients = new();
    private readonly RecordingTokenPrincipalFactory _principals = new();

    private TokenService CreateService()
    {
        _clients.Clients["svc"] = new Client("svc", "unused", ["Writer"]);
        return new TokenService(
            new ClientTokenService(_clients),
            new TokenExchangeService(new ClientTokenService(_clients), TimeProvider.System),
            new TokenGrantFactory(Options.Create(new IdpTokenOptions())),
            _principals);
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
        var request = new TokenRequest((TokenGrantType)42, null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.IssueAsync(request, CancellationToken.None));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task A_token_exchange_without_a_client_is_an_invalid_grant(string? clientId)
    {
        var service = CreateService();
        var subject = new SubjectToken("user-1", ["Operator"], ["aud-a"], DateTimeOffset.UtcNow.AddHours(1), null);

        var result = await service.IssueAsync(new TokenRequest(TokenGrantType.TokenExchange, clientId, subject), CancellationToken.None);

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
