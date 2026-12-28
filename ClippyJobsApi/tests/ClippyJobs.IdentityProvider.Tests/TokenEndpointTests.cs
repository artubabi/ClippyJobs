using System.Net;
using System.Net.Http.Json;
using ClippyJobs.IdentityProvider.Api;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ClippyJobs.IdentityProvider.Tests;

[Collection(IdpHostDefinition.Name)]
public class TokenEndpointTests(IdpFactory factory)
{
    private async Task<TokenValidationResult> ValidateAsync(string accessToken)
    {
        using var client = factory.CreateClient();
        var jwks = await client.GetStringAsync("/.well-known/jwks", CancellationToken.None);

        return await new JsonWebTokenHandler().ValidateTokenAsync(accessToken, new TokenValidationParameters
        {
            IssuerSigningKeys = new JsonWebKeySet(jwks).GetSigningKeys(),
            ValidIssuer = IdpFactory.Issuer,
            ValidAudience = "clippyjobs-api",
            RoleClaimType = "role",
        });
    }

    [Fact]
    public async Task Password_grant_returns_a_jwt_signed_with_the_published_key_and_the_roles_of_the_user()
    {
        using var client = factory.CreateClient();

        using var response = await TokenRequests.PasswordAsync(client, IdpFactory.UserLogin, IdpFactory.UserPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await TokenRequests.ReadJsonAsync(response);
        Assert.Equal("Bearer", body.GetProperty("token_type").GetString());
        var result = await ValidateAsync(body.GetProperty("access_token").GetString()!);
        Assert.True(result.IsValid, result.Exception?.Message);
        var roles = result.ClaimsIdentity.FindAll("role").Select(claim => claim.Value).Order().ToList();
        Assert.Equal(["Operator", "Reviewer"], roles);
        Assert.False(string.IsNullOrEmpty(result.ClaimsIdentity.FindFirst("sub")?.Value));
        Assert.False(string.IsNullOrEmpty(result.ClaimsIdentity.FindFirst("jti")?.Value));
    }

    [Fact]
    public async Task Password_grant_token_lives_sixty_minutes()
    {
        using var client = factory.CreateClient();

        using var response = await TokenRequests.PasswordAsync(client, IdpFactory.UserLogin, IdpFactory.UserPassword);

        var body = await TokenRequests.ReadJsonAsync(response);
        Assert.InRange(body.GetProperty("expires_in").GetInt32(), 3590, 3600);
    }

    [Fact]
    public async Task Client_credentials_grant_returns_a_token_with_the_roles_of_the_client()
    {
        using var client = factory.CreateClient();

        using var response = await TokenRequests.ClientCredentialsAsync(client, IdpFactory.ClientId, IdpFactory.ClientSecret);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await TokenRequests.ReadJsonAsync(response);
        Assert.InRange(body.GetProperty("expires_in").GetInt32(), 890, 900);
        var result = await ValidateAsync(body.GetProperty("access_token").GetString()!);
        Assert.True(result.IsValid, result.Exception?.Message);
        Assert.Equal(IdpFactory.ClientId, result.ClaimsIdentity.FindFirst("sub")?.Value);
        Assert.Equal(["Writer"], result.ClaimsIdentity.FindAll("role").Select(claim => claim.Value));
    }

    [Theory]
    [InlineData(IdpFactory.UserLogin, "wrong-password")]
    [InlineData("nobody", "whatever")]
    public async Task Invalid_user_credentials_return_the_same_generic_invalid_grant(string login, string password)
    {
        using var client = factory.CreateClient();

        using var response = await TokenRequests.PasswordAsync(client, login, password);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await TokenRequests.ReadJsonAsync(response);
        Assert.Equal("invalid_grant", body.GetProperty("error").GetString());
        Assert.Equal("The credentials are invalid.", body.GetProperty("error_description").GetString());
        Assert.DoesNotContain("access_token", body.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Wrong_client_secret_is_rejected()
    {
        using var client = factory.CreateClient();

        using var response = await TokenRequests.ClientCredentialsAsync(client, IdpFactory.ClientId, "wrong-secret");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await TokenRequests.ReadJsonAsync(response);
        Assert.Equal("invalid_client", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Plain_http_is_refused()
    {
        using var client = factory.CreateClient();
        client.BaseAddress = new Uri("http://localhost");

        using var response = await TokenRequests.ClientCredentialsAsync(client, IdpFactory.ClientId, IdpFactory.ClientSecret);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain("access_token", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_grant_type_is_rejected()
    {
        using var client = factory.CreateClient();

        using var response = await client.PostAsync(
            "/connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "authorization_code", ["code"] = "x" }),
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Token_endpoint_is_rate_limited_per_client()
    {
        using var limited = factory.WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:Token:TokenLimit", "3"));
        using var client = limited.CreateClient();

        var statuses = new List<HttpStatusCode>();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await TokenRequests.PasswordAsync(client, IdpFactory.UserLogin, "wrong");
            statuses.Add(response.StatusCode);
        }

        Assert.Equal([HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests], statuses);
    }

    [Fact]
    public async Task Token_exchange_does_not_use_the_strict_limit_of_the_other_grants()
    {
        using var limited = factory.WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:Token:TokenLimit", "1"));
        using var client = limited.CreateClient();
        var statuses = new List<HttpStatusCode>();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:token-exchange",
                ["client_id"] = IdpFactory.FirstExchangeClient,
                ["client_secret"] = IdpFactory.ExchangeSecret,
                ["subject_token"] = "not-a-token",
                ["subject_token_type"] = "urn:ietf:params:oauth:token-type:access_token",
            });
            using var response = await client.PostAsync("/connect/token", form, CancellationToken.None);
            statuses.Add(response.StatusCode);
        }

        Assert.Equal([HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.BadRequest], statuses);
    }

    [Fact]
    public async Task Rate_limited_response_is_problem_details_with_the_rate_limit_code()
    {
        using var limited = factory.WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:Token:TokenLimit", "1"));
        using var client = limited.CreateClient();
        using var first = await TokenRequests.PasswordAsync(client, IdpFactory.UserLogin, "wrong");

        using var second = await TokenRequests.PasswordAsync(client, IdpFactory.UserLogin, "wrong");

        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
        var body = await TokenRequests.ReadJsonAsync(second);
        Assert.Equal("rate_limit.exceeded", body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Discovery_document_publishes_the_configured_issuer_and_the_token_endpoint()
    {
        using var client = factory.CreateClient();

        var discovery = await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/.well-known/openid-configuration", CancellationToken.None);

        Assert.Equal(IdpFactory.Issuer, discovery.GetProperty("issuer").GetString());
        Assert.EndsWith(OpenIddictSetup.TokenEndpointPath, discovery.GetProperty("token_endpoint").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Jwks_publishes_only_the_public_part_of_the_signing_key()
    {
        using var client = factory.CreateClient();

        var jwks = await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/.well-known/jwks", CancellationToken.None);

        var key = Assert.Single(jwks.GetProperty("keys").EnumerateArray());
        Assert.Equal("RSA", key.GetProperty("kty").GetString());
        Assert.False(string.IsNullOrEmpty(key.GetProperty("kid").GetString()));
        Assert.False(key.TryGetProperty("d", out _));
        Assert.False(key.TryGetProperty("p", out _));
    }
}
