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
        var body = await TokenRequests.ReadJsonAsync(response);
        Assert.True(body.GetProperty("error").GetString() is "invalid_target" or "invalid_request" or "invalid_grant");
        Assert.DoesNotContain("access_token", body.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_direct_token_for_the_resource_is_exchanged_by_the_client_of_that_audience_and_by_no_other()
    {
        using var direct = await PasswordAsync(IdpFactory.UserPassword, [IdpFactory.ResourceUri]);
        var subject = (await TokenRequests.ReadJsonAsync(direct)).GetProperty("access_token").GetString()!;

        async Task<HttpResponseMessage> ExchangeAsync(string clientId)
        {
            using var client = factory.CreateClient();
            return await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:token-exchange",
                ["client_id"] = clientId,
                ["client_secret"] = IdpFactory.ExchangeSecret,
                ["subject_token"] = subject,
                ["subject_token_type"] = "urn:ietf:params:oauth:token-type:access_token",
            }), CancellationToken.None);
        }

        using var accepted = await ExchangeAsync(IdpFactory.SecondExchangeClient);
        using var refused = await ExchangeAsync(IdpFactory.FirstExchangeClient);

        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var token = new JsonWebToken((await TokenRequests.ReadJsonAsync(accepted)).GetProperty("access_token").GetString());
        Assert.Equal([IdpFactory.FirstAudience], token.Audiences);
        Assert.Equal(IdpFactory.SecondExchangeClient, token.GetPayloadValue<JsonElement>("act").GetProperty("sub").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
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
