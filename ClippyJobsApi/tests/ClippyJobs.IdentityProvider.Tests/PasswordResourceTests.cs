using System.Net;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;

namespace ClippyJobs.IdentityProvider.Tests;

/// <summary>The password grant with a <c>resource</c> (RFC 8707): the token is for the configured audience with its scopes and lifetime (task 33, stage 2c).</summary>
[Collection(IdpHostDefinition.Name)]
public class PasswordResourceTests(IdpFactory factory)
{
    private async Task<HttpResponseMessage> PasswordAsync(string password, IReadOnlyList<string>? resources)
    {
        using var client = factory.CreateClient();
        return await TokenRequests.PasswordAsync(client, IdpFactory.UserLogin, password, resources);
    }

    [Fact]
    public async Task A_configured_resource_gives_its_audience_scope_and_lifetime_and_the_roles_of_the_user()
    {
        using var response = await PasswordAsync(IdpFactory.UserPassword, [IdpFactory.ResourceUri]);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await TokenRequests.ReadJsonAsync(response);
        Assert.InRange(body.GetProperty("expires_in").GetInt32(), 410, 420);
        var token = new JsonWebToken(body.GetProperty("access_token").GetString());
        Assert.Equal([IdpFactory.ResourceAudience], token.Audiences);
        Assert.Equal("read-resource", token.GetPayloadValue<string>("scope"));
        Assert.Equal(["Operator", "Reviewer"], token.Claims.Where(claim => claim.Type == "role").Select(claim => claim.Value).Order());
        Assert.False(token.TryGetPayloadValue<JsonElement>("act", out _));
    }

    [Fact]
    public async Task Without_a_resource_the_token_is_the_usual_one()
    {
        using var response = await PasswordAsync(IdpFactory.UserPassword, null);

        var token = new JsonWebToken((await TokenRequests.ReadJsonAsync(response)).GetProperty("access_token").GetString());
        Assert.Equal(["clippyjobs-api"], token.Audiences);
        Assert.False(token.TryGetPayloadValue<string>("scope", out _));
    }

    [Theory]
    [InlineData("http://resource.test/other")]
    [InlineData("HTTP://RESOURCE.TEST/api")]
    [InlineData("not-a-uri")]
    public async Task An_unknown_or_malformed_resource_is_refused(string resource)
    {
        using var response = await PasswordAsync(IdpFactory.UserPassword, [resource]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain("access_token", await response.Content.ReadAsStringAsync(CancellationToken.None), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_resources_are_refused()
    {
        using var response = await PasswordAsync(IdpFactory.UserPassword, [IdpFactory.ResourceUri, "http://resource.test/other"]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_wrong_password_with_a_known_resource_is_the_generic_invalid_grant()
    {
        using var wrongPassword = await PasswordAsync("wrong", [IdpFactory.ResourceUri]);

        Assert.Equal(HttpStatusCode.BadRequest, wrongPassword.StatusCode);
        var body = await TokenRequests.ReadJsonAsync(wrongPassword);
        Assert.Equal("invalid_grant", body.GetProperty("error").GetString());
        Assert.DoesNotContain("access_token", body.ToString(), StringComparison.Ordinal);
    }
}
