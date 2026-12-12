using ClippyJobs.IdentityProvider.Application.Clients;
using ClippyJobs.IdentityProvider.Application.Tokens;
using ClippyJobs.IdentityProvider.Domain.Clients;
using Microsoft.Extensions.Time.Testing;

namespace ClippyJobs.IdentityProvider.Application.Tests;

public class TokenExchangeServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeClientDirectory _clients = new();
    private readonly FakeTimeProvider _clock = new(Now);

    private TokenExchangeService CreateService()
    {
        _clients.Clients["first"] = new Client("first", "unused", [], [new ExchangeRule("aud-a", "aud-b", ["read-b"], TimeSpan.FromMinutes(10))]);
        _clients.Clients["second"] = new Client("second", "unused", [], [new ExchangeRule("aud-b", "aud-a", ["read-a"], TimeSpan.FromMinutes(2), "first")]);
        _clients.Clients["plain"] = new Client("plain", "unused", ["Writer"]);
        return new TokenExchangeService(new ClientTokenService(_clients), _clock);
    }

    private static SubjectToken Subject(string audience = "aud-a", int minutesLeft = 60, string? actor = null) =>
        new("user-1", ["Operator", "Reviewer"], [audience], Now.AddMinutes(minutesLeft), actor);

    [Fact]
    public async Task A_matching_rule_gives_a_grant_for_the_rule_audience_with_the_roles_of_the_subject_and_the_client_as_actor()
    {
        var grant = await CreateService().ExchangeAsync("first", Subject(), "aud-b", ["read-b"], CancellationToken.None);

        Assert.NotNull(grant);
        Assert.Equal("user-1", grant.Subject);
        Assert.Equal(["Operator", "Reviewer"], grant.Roles);
        Assert.Equal("aud-b", grant.Audience);
        Assert.Equal(["read-b"], grant.Scopes);
        Assert.Equal("first", grant.Actor);
        Assert.Equal(TimeSpan.FromMinutes(10), grant.Lifetime);
    }

    [Fact]
    public async Task Without_a_requested_audience_or_scope_the_rule_decides()
    {
        var grant = await CreateService().ExchangeAsync("first", Subject(), null, [], CancellationToken.None);

        Assert.NotNull(grant);
        Assert.Equal("aud-b", grant.Audience);
        Assert.Equal(["read-b"], grant.Scopes);
    }

    [Fact]
    public async Task The_token_never_outlives_the_subject_token()
    {
        var grant = await CreateService().ExchangeAsync("first", Subject(minutesLeft: 3), "aud-b", [], CancellationToken.None);

        Assert.Equal(TimeSpan.FromMinutes(3), grant!.Lifetime);
    }

    [Fact]
    public async Task An_expired_subject_token_is_refused()
    {
        var grant = await CreateService().ExchangeAsync("first", Subject(minutesLeft: 0), "aud-b", [], CancellationToken.None);

        Assert.Null(grant);
    }

    [Fact]
    public async Task A_subject_token_of_another_audience_is_refused()
    {
        var grant = await CreateService().ExchangeAsync("first", Subject(audience: "aud-b"), "aud-b", [], CancellationToken.None);

        Assert.Null(grant);
    }

    [Fact]
    public async Task A_direct_subject_token_is_refused_where_the_rule_names_an_actor()
    {
        var grant = await CreateService().ExchangeAsync("second", Subject(audience: "aud-b"), "aud-a", [], CancellationToken.None);

        Assert.Null(grant);
    }

    [Fact]
    public async Task A_subject_token_delegated_by_the_named_actor_is_accepted_and_the_new_token_names_the_exchanging_client()
    {
        var grant = await CreateService().ExchangeAsync("second", Subject(audience: "aud-b", actor: "first"), "aud-a", [], CancellationToken.None);

        Assert.Equal("second", grant!.Actor);
        Assert.Equal("aud-a", grant.Audience);
    }

    [Theory]
    [InlineData("second")]
    [InlineData("other")]
    [InlineData("")]
    public async Task A_subject_token_delegated_by_anyone_else_is_refused(string actor)
    {
        var grant = await CreateService().ExchangeAsync("second", Subject(audience: "aud-b", actor: actor), "aud-a", [], CancellationToken.None);

        Assert.Null(grant);
    }

    [Fact]
    public async Task A_delegated_subject_token_is_refused_where_the_rule_wants_a_direct_one()
    {
        var grant = await CreateService().ExchangeAsync("first", Subject(actor: "second"), "aud-b", [], CancellationToken.None);

        Assert.Null(grant);
    }

    [Theory]
    [InlineData("aud-c")]
    [InlineData("aud-a")]
    public async Task An_audience_the_client_may_not_ask_for_is_refused(string audience)
    {
        var grant = await CreateService().ExchangeAsync("first", Subject(), audience, [], CancellationToken.None);

        Assert.Null(grant);
    }

    [Fact]
    public async Task A_scope_outside_the_rule_is_refused()
    {
        var grant = await CreateService().ExchangeAsync("first", Subject(), "aud-b", ["read-b", "write-b"], CancellationToken.None);

        Assert.Null(grant);
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("unknown")]
    public async Task A_client_without_rules_cannot_exchange(string clientId)
    {
        var grant = await CreateService().ExchangeAsync(clientId, Subject(), "aud-b", [], CancellationToken.None);

        Assert.Null(grant);
    }
}
