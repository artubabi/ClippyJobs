using ClippyJobs.IdentityProvider.Application.Tokens;
using Microsoft.Extensions.Options;

namespace ClippyJobs.IdentityProvider.Application.Tests;

public class TokenGrantFactoryTests
{
    private static readonly TokenGrantFactory Factory = new(Options.Create(new IdpTokenOptions()));

    [Fact]
    public void A_user_grant_has_the_subject_the_roles_the_audience_and_the_given_lifetime()
    {
        var grant = Factory.ForUser("user-1", ["Operator", "Reviewer"], TimeSpan.FromMinutes(40));

        Assert.Equal("user-1", grant.Subject);
        Assert.Equal(["Operator", "Reviewer"], grant.Roles.Order());
        Assert.Equal("clippyjobs-api", grant.Audience);
        Assert.Equal(TimeSpan.FromMinutes(40), grant.Lifetime);
    }

    [Fact]
    public void A_client_grant_uses_the_client_id_as_subject_and_a_shorter_lifetime()
    {
        var grant = Factory.ForClient("svc", ["Writer"]);

        Assert.Equal("svc", grant.Subject);
        Assert.Equal(["Writer"], grant.Roles);
        Assert.Equal(TimeSpan.FromMinutes(15), grant.Lifetime);
    }

    [Fact]
    public void A_grant_without_roles_has_none()
    {
        Assert.Empty(Factory.ForClient("svc", []).Roles);
    }

    [Fact]
    public void The_client_lifetime_and_the_audience_come_from_the_options()
    {
        var factory = new TokenGrantFactory(Options.Create(new IdpTokenOptions { Audience = "other", ClientTokenLifetimeMinutes = 2 }));

        Assert.Equal("other", factory.ForUser("user-1", [], TimeSpan.FromMinutes(1)).Audience);
        Assert.Equal(TimeSpan.FromMinutes(2), factory.ForClient("c", []).Lifetime);
    }
}
