using System.Security.Claims;
using ClippyJobs.IdentityProvider.Api.Endpoints;
using ClippyJobs.IdentityProvider.Application.Tokens;
using ClippyJobs.IdentityProvider.Infrastructure.Provisioning;
using ClippyJobs.IdentityProvider.Infrastructure.Tokens;
using Microsoft.IdentityModel.JsonWebTokens;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ClippyJobs.IdentityProvider.Tests;

public class TokenExchangeUnitTests
{
    private static readonly DateTimeOffset Expiry = new(2026, 12, 12, 13, 0, 0, TimeSpan.Zero);

    private static ClaimsPrincipal SubjectPrincipal(string? act = null)
    {
        var identity = new ClaimsIdentity("test", Claims.Name, Claims.Role);
        identity.AddClaim(new Claim(Claims.Subject, "user-1"));
        identity.AddClaim(new Claim(Claims.Role, "Operator"));
        if (act is not null)
        {
            identity.AddClaim(new Claim("act", act, JsonClaimValueTypes.Json));
        }

        var principal = new ClaimsPrincipal(identity);
        principal.SetAudiences("aud-a");
        principal.SetExpirationDate(Expiry);
        return principal;
    }

    private static OpenIddictRequest Request(string? audience = "aud-b", string? scope = null)
    {
        var request = new OpenIddictRequest { GrantType = GrantTypes.TokenExchange, ClientId = "svc" };
        if (audience is not null)
        {
            request.Audiences = [audience];
        }

        request.Scope = scope;
        return request;
    }

    [Fact]
    public void A_token_exchange_request_maps_the_subject_token_claims_the_audience_and_the_scopes()
    {
        var request = TokenRequestMapper.Map(Request(scope: "read-b other"), SubjectPrincipal());

        Assert.Equal(TokenGrantType.TokenExchange, request.GrantType);
        Assert.Equal("svc", request.ClientId);
        Assert.Equal("aud-b", request.Audience);
        Assert.Equal(["read-b", "other"], request.Scopes);
        var subject = request.Subject!;
        Assert.Equal("user-1", subject.Subject);
        Assert.Equal(["Operator"], subject.Roles);
        Assert.Equal(["aud-a"], subject.Audiences);
        Assert.Equal(Expiry, subject.ExpiresAt);
        Assert.Null(subject.Actor);
    }

    [Fact]
    public void More_than_one_audience_maps_to_an_audience_that_matches_no_rule_instead_of_throwing()
    {
        var request = Request();
        request.Audiences = ["aud-b", "aud-c"];

        Assert.Equal(string.Empty, TokenRequestMapper.Map(request, SubjectPrincipal()).Audience);
    }

    [Fact]
    public void A_request_without_an_audience_leaves_it_to_the_rule()
    {
        var request = TokenRequestMapper.Map(Request(audience: null), SubjectPrincipal());

        Assert.Null(request.Audience);
        Assert.Empty(request.Scopes!);
    }

    [Theory]
    [InlineData("""{"sub":"first"}""", "first")]
    [InlineData("""{"x":1}""", "")]
    [InlineData("not json", "")]
    public void The_actor_of_the_subject_token_is_the_sub_of_its_act_claim_and_an_unreadable_one_matches_no_rule(string act, string expected)
    {
        var request = TokenRequestMapper.Map(Request(), SubjectPrincipal(act));

        Assert.Equal(expected, request.Subject!.Actor);
    }

    [Fact]
    public void A_token_exchange_without_the_subject_principal_cannot_be_mapped()
    {
        Assert.Throws<InvalidOperationException>(() => TokenRequestMapper.Map(Request()));
    }

    [Fact]
    public void A_delegated_grant_has_scopes_and_an_act_claim_with_the_actor()
    {
        var grant = new TokenGrant("user-1", ["Operator"], TimeSpan.FromMinutes(10), "aud-b", ["read-b"], "svc");

        var principal = new OpenIddictTokenPrincipalFactory().Create(grant);

        Assert.Equal(["read-b"], principal.GetScopes().ToArray());
        Assert.Equal(["aud-b"], principal.GetAudiences().ToArray());
        Assert.Equal("""{"sub":"svc"}""", principal.GetClaim("act"));
        Assert.All(principal.Claims, claim => Assert.Equal([Destinations.AccessToken], claim.GetDestinations().ToArray()));
    }

    [Fact]
    public void A_grant_without_actor_or_scopes_has_neither_claim()
    {
        var principal = new OpenIddictTokenPrincipalFactory().Create(new TokenGrant("user-1", ["Operator"], TimeSpan.FromMinutes(5), "aud-a"));

        Assert.Null(principal.GetClaim("act"));
        Assert.Empty(principal.GetScopes());
    }

    [Fact]
    public void The_exchange_audiences_and_scopes_of_all_clients_are_registered_once()
    {
        var options = new IdpOptions
        {
            Clients =
            [
                new IdpClientOptions { Exchange = [new IdpExchangeOptions { SubjectAudience = "a", Audience = "b", Scopes = ["read-b", "extra"], LifetimeMinutes = 5 }] },
                new IdpClientOptions { Exchange = [new IdpExchangeOptions { SubjectAudience = "b", Audience = "a", Scopes = ["read-a", "extra"], LifetimeMinutes = 5, SubjectActor = "one" }] },
                new IdpClientOptions(),
            ],
        };

        Assert.Equal(["b", "a"], options.ExchangeAudiences);
        Assert.Equal(["read-b", "extra", "read-a"], options.ExchangeScopes);
        var rule = options.Clients[1].Exchange.Single().ToRule();
        Assert.Equal(("one", TimeSpan.FromMinutes(5)), (rule.SubjectActor, rule.Lifetime));
        Assert.Null(options.Clients[0].Exchange.Single().ToRule().SubjectActor);
    }

    [Theory]
    [InlineData("", "b", "read", 5)]
    [InlineData("a", "", "read", 5)]
    [InlineData("a", "b", "", 5)]
    [InlineData("a", "b", "read", 0)]
    [InlineData("a", "b", "read", -1)]
    public void An_incomplete_exchange_rule_is_a_configuration_error(string subjectAudience, string audience, string scope, int minutes)
    {
        var options = new IdpExchangeOptions
        {
            SubjectAudience = subjectAudience,
            Audience = audience,
            Scopes = scope.Length == 0 ? [] : [scope],
            LifetimeMinutes = minutes,
        };

        Assert.Throws<InvalidOperationException>(options.ToRule);
    }
}
