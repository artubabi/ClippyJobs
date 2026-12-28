using ClippyJobs.IdentityProvider.Application.Tokens;
using ClippyJobs.IdentityProvider.Infrastructure.Tokens;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ClippyJobs.IdentityProvider.Tests;

public class OpenIddictTokenPrincipalFactoryTests
{
    private static readonly TokenGrantFactory Factory = new(Options.Create(new IdpTokenOptions()));
    private static readonly OpenIddictTokenPrincipalFactory Principals = new();

    [Fact]
    public void User_principal_has_subject_roles_audience_lifetime_and_access_token_destinations()
    {
        var principal = Principals.Create(Factory.ForUser("user-1", ["Operator", "Reviewer"], TimeSpan.FromMinutes(60)));

        Assert.Equal("user-1", principal.GetClaim(Claims.Subject));
        Assert.Equal(["Operator", "Reviewer"], principal.GetClaims(Claims.Role).Order());
        Assert.Equal(["clippyjobs-api"], principal.GetAudiences().ToArray());
        Assert.Equal(TimeSpan.FromMinutes(60), principal.GetAccessTokenLifetime());
        Assert.All(principal.Claims, claim => Assert.Equal([Destinations.AccessToken], claim.GetDestinations().ToArray()));
    }

    [Fact]
    public void Client_principal_uses_the_client_id_as_subject_and_a_shorter_lifetime()
    {
        var principal = Principals.Create(Factory.ForClient("svc", ["Writer"]));

        Assert.Equal("svc", principal.GetClaim(Claims.Subject));
        Assert.Equal(["Writer"], principal.GetClaims(Claims.Role).ToArray());
        Assert.Equal(["clippyjobs-api"], principal.GetAudiences().ToArray());
        Assert.Equal(TimeSpan.FromMinutes(15), principal.GetAccessTokenLifetime());
        Assert.All(principal.Claims, claim => Assert.Equal([Destinations.AccessToken], claim.GetDestinations().ToArray()));
    }

    [Fact]
    public void Principal_without_roles_has_no_role_claims()
    {
        Assert.Empty(Principals.Create(Factory.ForClient("svc", [])).GetClaims(Claims.Role));
    }

    [Fact]
    public void The_client_lifetime_and_the_audience_come_from_configuration()
    {
        var factory = new TokenGrantFactory(Options.Create(new IdpTokenOptions { Audience = "other", ClientTokenLifetimeMinutes = 2 }));

        Assert.Equal(["other"], Principals.Create(factory.ForUser("user-1", [], TimeSpan.FromMinutes(60))).GetAudiences().ToArray());
        Assert.Equal(TimeSpan.FromMinutes(2), Principals.Create(factory.ForClient("c", [])).GetAccessTokenLifetime());
    }
}
