using System.Net;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;

namespace ClippyJobs.IdentityProvider.Tests;

/// <summary>The token exchange grant (RFC 8693) with two configured clients: "first" (direct token to the second audience) and "second" (token that "first" made to the first audience).</summary>
[Collection(IdpHostDefinition.Name)]
public class TokenExchangeTests(IdpFactory factory)
{
    private const string GrantType = "urn:ietf:params:oauth:grant-type:token-exchange";
    private const string AccessTokenType = "urn:ietf:params:oauth:token-type:access_token";

    private async Task<string> UserTokenAsync()
    {
        using var client = factory.CreateClient();
        using var response = await TokenRequests.PasswordAsync(client, IdpFactory.UserLogin, IdpFactory.UserPassword);
        return (await TokenRequests.ReadJsonAsync(response)).GetProperty("access_token").GetString()!;
    }

    private async Task<HttpResponseMessage> ExchangeAsync(string clientId, string subjectToken, string? audience = null, string? scope = null, string secret = "")
    {
        using var client = factory.CreateClient();
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = GrantType,
            ["client_id"] = clientId,
            ["client_secret"] = secret.Length > 0 ? secret : IdpFactory.ExchangeSecret,
            ["subject_token"] = subjectToken,
            ["subject_token_type"] = AccessTokenType,
        };
        if (audience is not null)
        {
            form["audience"] = audience;
        }

        if (scope is not null)
        {
            form["scope"] = scope;
        }

        return await client.PostAsync("/connect/token", new FormUrlEncodedContent(form), CancellationToken.None);
    }

    private static JsonWebToken Parse(JsonElement body) => new(body.GetProperty("access_token").GetString());

    [Fact]
    public async Task An_exchange_gives_a_token_for_the_new_audience_with_the_scope_the_roles_the_actor_and_the_configured_lifetime()
    {
        var subject = await UserTokenAsync();

        using var response = await ExchangeAsync(IdpFactory.FirstExchangeClient, subject, IdpFactory.SecondAudience, "read-second");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await TokenRequests.ReadJsonAsync(response);
        Assert.InRange(body.GetProperty("expires_in").GetInt32(), 590, 600);
        var token = Parse(body);
        var original = new JsonWebToken(subject);
        Assert.Equal(original.Subject, token.Subject);
        Assert.Equal([IdpFactory.SecondAudience], token.Audiences);
        Assert.Equal(["Operator", "Reviewer"], token.Claims.Where(claim => claim.Type == "role").Select(claim => claim.Value).Order());
        Assert.Equal("read-second", token.GetPayloadValue<string>("scope"));
        Assert.Equal(IdpFactory.FirstExchangeClient, token.GetPayloadValue<JsonElement>("act").GetProperty("sub").GetString());
        Assert.True(token.ValidTo <= original.ValidTo);
    }

    [Fact]
    public async Task Without_a_requested_audience_or_scope_the_rule_decides()
    {
        using var response = await ExchangeAsync(IdpFactory.FirstExchangeClient, await UserTokenAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var token = Parse(await TokenRequests.ReadJsonAsync(response));
        Assert.Equal([IdpFactory.SecondAudience], token.Audiences);
        Assert.Equal("read-second", token.GetPayloadValue<string>("scope"));
    }

    [Fact]
    public async Task The_second_hop_takes_the_token_of_the_first_and_names_the_second_client_as_actor()
    {
        using var first = await ExchangeAsync(IdpFactory.FirstExchangeClient, await UserTokenAsync());
        var narrow = (await TokenRequests.ReadJsonAsync(first)).GetProperty("access_token").GetString()!;

        using var response = await ExchangeAsync(IdpFactory.SecondExchangeClient, narrow, IdpFactory.FirstAudience);

        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(CancellationToken.None));
        var body = await TokenRequests.ReadJsonAsync(response);
        Assert.InRange(body.GetProperty("expires_in").GetInt32(), 110, 120);
        var token = Parse(body);
        Assert.Equal([IdpFactory.FirstAudience], token.Audiences);
        Assert.Equal("read-first", token.GetPayloadValue<string>("scope"));
        Assert.Equal(IdpFactory.SecondExchangeClient, token.GetPayloadValue<JsonElement>("act").GetProperty("sub").GetString());
        Assert.True(token.ValidTo <= new JsonWebToken(narrow).ValidTo);
    }

    [Fact]
    public async Task A_token_cannot_be_exchanged_again_by_the_client_that_made_it_or_by_one_that_wants_a_direct_token()
    {
        using var first = await ExchangeAsync(IdpFactory.FirstExchangeClient, await UserTokenAsync());
        var narrow = (await TokenRequests.ReadJsonAsync(first)).GetProperty("access_token").GetString()!;
        using var second = await ExchangeAsync(IdpFactory.SecondExchangeClient, narrow);
        Assert.True(second.StatusCode == HttpStatusCode.OK, await second.Content.ReadAsStringAsync(CancellationToken.None));
        var last = (await TokenRequests.ReadJsonAsync(second)).GetProperty("access_token").GetString()!;

        using var byTheSameClient = await ExchangeAsync(IdpFactory.FirstExchangeClient, narrow);
        using var lastAgain = await ExchangeAsync(IdpFactory.SecondExchangeClient, last);
        using var directToken = await ExchangeAsync(IdpFactory.SecondExchangeClient, await UserTokenAsync());

        Assert.Equal(HttpStatusCode.BadRequest, byTheSameClient.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, lastAgain.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, directToken.StatusCode);
    }

    [Theory]
    [InlineData("clippyjobs-other", null)]
    [InlineData(IdpFactory.FirstAudience, null)]
    [InlineData(IdpFactory.SecondAudience, "read-first")]
    [InlineData(IdpFactory.SecondAudience, "write-second")]
    public async Task An_audience_or_scope_outside_the_rule_of_the_client_is_refused(string audience, string? scope)
    {
        using var response = await ExchangeAsync(IdpFactory.FirstExchangeClient, await UserTokenAsync(), audience, scope);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain("access_token", await response.Content.ReadAsStringAsync(CancellationToken.None), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_client_without_the_permission_cannot_exchange()
    {
        using var response = await ExchangeAsync(IdpFactory.ClientId, await UserTokenAsync(), secret: IdpFactory.ClientSecret);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("unauthorized_client", (await TokenRequests.ReadJsonAsync(response)).GetProperty("error").GetString());
    }

    [Fact]
    public async Task A_wrong_client_secret_is_refused()
    {
        using var response = await ExchangeAsync(IdpFactory.FirstExchangeClient, await UserTokenAsync(), secret: "wrong-secret");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData("a.b.c")]
    public async Task A_subject_token_that_is_not_a_token_of_this_provider_is_refused(string subject)
    {
        using var response = await ExchangeAsync(IdpFactory.FirstExchangeClient, subject);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_tampered_subject_token_is_refused()
    {
        var subject = await UserTokenAsync();

        using var response = await ExchangeAsync(IdpFactory.FirstExchangeClient, subject[..^4] + "AAAA");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_request_without_a_subject_token_is_refused()
    {
        using var client = factory.CreateClient();
        using var response = await client.PostAsync(
            "/connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = GrantType, ["client_id"] = IdpFactory.FirstExchangeClient, ["client_secret"] = IdpFactory.ExchangeSecret }),
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_password_and_client_credentials_grants_are_unchanged_and_their_tokens_carry_no_actor_or_scope()
    {
        var token = new JsonWebToken(await UserTokenAsync());

        Assert.Equal(["clippyjobs-api"], token.Audiences);
        Assert.False(token.TryGetPayloadValue<JsonElement>("act", out _));
        Assert.False(token.TryGetPayloadValue<string>("scope", out _));
    }
}
