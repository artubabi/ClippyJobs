using ClippyJobs.IdentityProvider.Application.Tokens;

namespace ClippyJobs.IdentityProvider.Application.Tests;

public class IdpTokenOptionsTests
{
    private static IdpResourceOptions Resource(string uri = "http://r.test/x") => new() { Uri = uri, Audience = "aud", Scopes = ["read"], LifetimeMinutes = 5 };

    [Fact]
    public void No_resource_and_a_complete_one_are_valid()
    {
        Assert.True(IdpTokenOptions.IsValid(new IdpTokenOptions()));
        Assert.True(IdpTokenOptions.IsValid(new IdpTokenOptions { Resources = [Resource()] }));
    }

    [Theory]
    [InlineData("relative/path", "aud", "read", 5)]
    [InlineData("", "aud", "read", 5)]
    [InlineData("http://r.test/x", "", "read", 5)]
    [InlineData("http://r.test/x", "aud", "", 5)]
    [InlineData("http://r.test/x", "aud", "read", 0)]
    public void An_incomplete_resource_is_invalid(string uri, string audience, string scope, int minutes)
    {
        var resource = new IdpResourceOptions { Uri = uri, Audience = audience, Scopes = [scope], LifetimeMinutes = minutes };

        Assert.False(IdpTokenOptions.IsValid(new IdpTokenOptions { Resources = [resource] }));
    }

    [Theory]
    [InlineData("ftp://r.test/x")]
    [InlineData("http://r.test/x#part")]
    [InlineData("http://user:pw@r.test/x")]
    public void A_resource_uri_with_another_scheme_a_fragment_or_user_information_is_invalid(string uri) =>
        Assert.False(IdpTokenOptions.IsValid(new IdpTokenOptions { Resources = [Resource(uri)] }));

    [Fact]
    public void A_scope_with_whitespace_is_invalid() =>
        Assert.False(IdpTokenOptions.IsValid(new IdpTokenOptions { Resources = [new IdpResourceOptions { Uri = "http://r.test/x", Audience = "aud", Scopes = ["read write"], LifetimeMinutes = 5 }] }));

    [Fact]
    public void Two_spellings_of_one_uri_are_a_repeated_resource() =>
        Assert.False(IdpTokenOptions.IsValid(new IdpTokenOptions { Resources = [Resource("http://r.test/x"), Resource("HTTP://R.TEST/x")] }));

    [Fact]
    public void A_resource_without_scopes_or_a_repeated_uri_is_invalid()
    {
        Assert.False(IdpTokenOptions.IsValid(new IdpTokenOptions { Resources = [new IdpResourceOptions { Uri = "http://r.test/x", Audience = "aud", LifetimeMinutes = 5 }] }));
        Assert.False(IdpTokenOptions.IsValid(new IdpTokenOptions { Resources = [Resource(), Resource()] }));
    }
}
