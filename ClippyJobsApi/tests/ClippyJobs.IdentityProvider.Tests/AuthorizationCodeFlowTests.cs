using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;

namespace ClippyJobs.IdentityProvider.Tests;

[Collection(IdpHostDefinition.Name)]
public class AuthorizationCodeFlowTests(IdpFactory factory)
{
    private static Task<string> SessionAsync(HttpClient client) => CodeFlow.SessionAsync(client, IdpFactory.UserLogin, IdpFactory.UserPassword);

    private WebApplicationFactory<Api.AssemblyMarker> WithClock(ManualClock clock) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(clock)));

    private int Count(string where)
    {
        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand($"SELECT COUNT(*) FROM idp.OpenIddictTokens WHERE {where}", connection);
        return (int)command.ExecuteScalar()!;
    }

    private static async Task AssertRefusedAsync(HttpResponseMessage response, string error, HttpStatusCode status = HttpStatusCode.BadRequest)
    {
        Assert.Equal(status, response.StatusCode);
        var body = await TokenRequests.ReadJsonAsync(response);
        Assert.Equal(error, body.GetProperty("error").GetString());
        Assert.DoesNotContain("access_token", body.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_session_the_browser_goes_to_the_sign_in_page_and_from_there_back_to_the_same_request()
    {
        using var client = factory.CreateClient();

        using var response = await CodeFlow.AuthorizeAsync(client, cookie: null);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.OriginalString;
        Assert.StartsWith("/login?returnUrl=", location, StringComparison.Ordinal);
        var returnUrl = QueryHelpers.ParseQuery(location[location.IndexOf('?', StringComparison.Ordinal)..])["returnUrl"].Single()!;
        Assert.StartsWith("/idp/connect/authorize?", returnUrl, StringComparison.Ordinal);
        Assert.Equal(response.RequestMessage!.RequestUri!.PathAndQuery, returnUrl["/idp".Length..]);
    }

    [Theory]
    [InlineData("idp-session=garbage")]
    [InlineData("other=1")]
    public async Task An_unreadable_session_is_no_session(string cookie)
    {
        using var client = factory.CreateClient();

        using var response = await CodeFlow.AuthorizeAsync(client, cookie);

        Assert.StartsWith("/login?", response.Headers.Location!.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_second_tab_gets_a_code_without_a_password()
    {
        using var client = factory.CreateClient();
        var cookie = await SessionAsync(client);

        using var first = await CodeFlow.RedeemAsync(client, await CodeFlow.CodeAsync(client, cookie));
        using var second = await CodeFlow.RedeemAsync(client, await CodeFlow.CodeAsync(client, cookie));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (first.StatusCode, second.StatusCode));
    }

    [Fact]
    public async Task A_code_works_only_once()
    {
        using var client = factory.CreateClient();
        var code = await CodeFlow.CodeAsync(client, await SessionAsync(client));
        using var first = await CodeFlow.RedeemAsync(client, code);

        using var second = await CodeFlow.RedeemAsync(client, code);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        await AssertRefusedAsync(second, "invalid_grant");
    }

    [Fact]
    public async Task A_code_is_refused_after_a_minute()
    {
        var clock = new ManualClock();
        await using var host = WithClock(clock);
        using var client = host.CreateClient();
        var cookie = await SessionAsync(client);
        var late = await CodeFlow.CodeAsync(client, cookie);
        clock.Offset = TimeSpan.FromSeconds(50);
        var inTime = await CodeFlow.CodeAsync(client, cookie);

        clock.Offset = TimeSpan.FromSeconds(65);
        using var refused = await CodeFlow.RedeemAsync(client, late);
        using var accepted = await CodeFlow.RedeemAsync(client, inTime);

        await AssertRefusedAsync(refused, "invalid_grant");
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    [Theory]
    [InlineData("code_verifier", "wrong-verifier-wrong-verifier-wrong-verifier-123", "invalid_grant")]
    [InlineData("code_verifier", null, "invalid_request")]
    [InlineData("redirect_uri", "http://localhost:4200/auth/callback", "invalid_grant")]
    [InlineData("client_id", null, "invalid_request")]
    public async Task A_code_needs_its_verifier_its_redirect_address_and_its_client(string parameter, string? value, string error)
    {
        using var client = factory.CreateClient();
        var code = await CodeFlow.CodeAsync(client, await SessionAsync(client));

        using var response = await CodeFlow.RedeemAsync(client, code, [(parameter, value)]);

        await AssertRefusedAsync(response, error);
    }

    [Fact]
    public async Task Another_client_cannot_redeem_the_code()
    {
        using var client = factory.CreateClient();
        var code = await CodeFlow.CodeAsync(client, await SessionAsync(client));

        using var response = await CodeFlow.RedeemAsync(client, code, [("client_id", IdpFactory.ClientId), ("client_secret", IdpFactory.ClientSecret)]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain("access_token", await response.Content.ReadAsStringAsync(CancellationToken.None), StringComparison.Ordinal);
    }

    public static TheoryData<string, string?> RefusedAuthorizationRequests() => new()
    {
        { "code_challenge", null },
        { "code_challenge_method", "plain" },
        // Without a method the standard means "plain"
        { "code_challenge_method", null },
        { "redirect_uri", "https://attacker.example/auth/callback" },
        { "redirect_uri", IdpFactory.RedirectUri + "/" },
        { "client_id", "unknown" },
        { "client_id", IdpFactory.ClientId },
        { "response_type", "token" },
        { "scope", "read-second" },
        { "scope", "openid" },
        { "scope", "offline_access" },
        { "resource", "https://mcp:8443/mcp" },
    };

    [Theory]
    [MemberData(nameof(RefusedAuthorizationRequests))]
    public async Task A_wrong_authorization_request_gives_no_code_and_never_leaves_for_another_address(string parameter, string? value)
    {
        using var client = factory.CreateClient();
        var cookie = await SessionAsync(client);

        using var response = await CodeFlow.AuthorizeAsync(client, cookie, [(parameter, value)]);

        var location = response.Headers.Location?.OriginalString ?? string.Empty;
        Assert.DoesNotContain("code=", location, StringComparison.Ordinal);
        Assert.True(
            response.StatusCode == HttpStatusCode.BadRequest || location.StartsWith(IdpFactory.RedirectUri + "?error=", StringComparison.Ordinal),
            $"{response.StatusCode} {location}");
    }

    [Fact]
    public async Task Every_token_of_a_session_ends_with_the_session_and_then_the_password_is_needed()
    {
        var clock = new ManualClock();
        await using var host = WithClock(clock);
        using var client = host.CreateClient();
        var cookie = await SessionAsync(client);
        using var first = await CodeFlow.RedeemAsync(client, await CodeFlow.CodeAsync(client, cookie));

        clock.Offset = TimeSpan.FromMinutes(59);
        using var second = await CodeFlow.RedeemAsync(client, await CodeFlow.CodeAsync(client, cookie));
        clock.Offset = TimeSpan.FromMinutes(60);
        using var ended = await CodeFlow.AuthorizeAsync(client, cookie);

        Assert.InRange((await TokenRequests.ReadJsonAsync(first)).GetProperty("expires_in").GetInt32(), 3580, 3600);
        Assert.InRange((await TokenRequests.ReadJsonAsync(second)).GetProperty("expires_in").GetInt32(), 40, 60);
        Assert.StartsWith("/login?", ended.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.False(second.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task A_code_that_is_redeemed_late_gives_no_token_beyond_the_session()
    {
        var clock = new ManualClock();
        await using var host = WithClock(clock);
        using var client = host.CreateClient();
        var cookie = await SessionAsync(client);
        clock.Offset = new TimeSpan(0, 59, 15);
        var inTime = await CodeFlow.CodeAsync(client, cookie);
        var late = await CodeFlow.CodeAsync(client, cookie);

        clock.Offset = new TimeSpan(0, 59, 45);
        using var token = await CodeFlow.RedeemAsync(client, inTime);
        clock.Offset = new TimeSpan(0, 60, 5);
        using var refused = await CodeFlow.RedeemAsync(client, late);

        var body = await TokenRequests.ReadJsonAsync(token);
        Assert.InRange(body.GetProperty("expires_in").GetInt32(), 1, 15);
        Assert.False(new JsonWebToken(body.GetProperty("access_token").GetString()).TryGetPayloadValue<object>("session_end", out _));
        await AssertRefusedAsync(refused, "invalid_grant");
    }

    [Fact]
    public async Task The_table_holds_a_row_for_a_code_and_none_for_an_access_token()
    {
        using var client = factory.CreateClient();
        var before = Count("1 = 1");

        var subject = await CodeFlow.AccessTokenAsync(client, IdpFactory.UserLogin, IdpFactory.UserPassword);
        using var clientToken = await TokenRequests.ClientCredentialsAsync(client, IdpFactory.ClientId, IdpFactory.ClientSecret);
        using var exchanged = await TokenRequests.ExchangeAsync(client, IdpFactory.FirstExchangeClient, IdpFactory.ExchangeSecret, subject);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (clientToken.StatusCode, exchanged.StatusCode));
        Assert.Equal(before + 1, Count("1 = 1"));
        Assert.Equal(0, Count("Type NOT LIKE '%authorization_code'"));
    }

    [Fact]
    public async Task Used_and_expired_codes_are_deleted_when_the_host_starts()
    {
        using var client = factory.CreateClient();
        var cookie = await SessionAsync(client);
        using var used = await CodeFlow.RedeemAsync(client, await CodeFlow.CodeAsync(client, cookie));
        await CodeFlow.CodeAsync(client, cookie);
        using (var connection = factory.Database.OpenConnection())
        {
            // OpenIddict compares the expiry with the real time, so the rows get older instead of the clock
            using var age = new SqlCommand("UPDATE idp.OpenIddictTokens SET CreationDate = DATEADD(hour, -3, CreationDate), ExpirationDate = DATEADD(hour, -3, ExpirationDate)", connection);
            age.ExecuteNonQuery();
        }

        await CodeFlow.CodeAsync(client, cookie);
        Assert.NotEqual(0, Count("Status = 'redeemed'"));
        Assert.True(Count("Status = 'valid'") >= 2);

        await using var restarted = factory.WithWebHostBuilder(_ => { });
        using var started = restarted.CreateClient();

        // The code that is still usable stays
        Assert.Equal(1, Count("1 = 1"));
    }

    [Fact]
    public async Task The_sign_in_sets_a_session_cookie_that_scripts_and_other_sites_cannot_use()
    {
        using var client = factory.CreateClient();

        using var response = await CodeFlow.SignInAsync(client, IdpFactory.UserLogin, IdpFactory.UserPassword);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var attributes = Assert.Single(response.Headers.GetValues("Set-Cookie")).Split("; ").Skip(1).Order(StringComparer.Ordinal);
        // No "expires": the browser forgets it when it closes
        Assert.Equal(["httponly", "path=/idp", "samesite=strict", "secure"], attributes);
    }

    [Fact]
    public async Task An_unknown_login_and_a_wrong_password_give_the_same_answer_without_a_cookie()
    {
        using var client = factory.CreateClient();

        using var wrongPassword = await CodeFlow.SignInAsync(client, IdpFactory.UserLogin, "wrong");
        using var unknownLogin = await CodeFlow.SignInAsync(client, "nobody", "wrong");
        using var empty = await client.PostAsJsonAsync("/account/login", new { }, CancellationToken.None);

        foreach (var response in new[] { wrongPassword, unknownLogin, empty })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.False(response.Headers.Contains("Set-Cookie"));
            Assert.Equal("The credentials are invalid.", (await TokenRequests.ReadJsonAsync(response)).GetProperty("detail").GetString());
        }
    }

    [Theory]
    [InlineData("application/x-www-form-urlencoded")]
    [InlineData("text/plain")]
    public async Task The_sign_in_refuses_what_a_form_of_another_site_can_send(string contentType)
    {
        using var client = factory.CreateClient();
        using var body = new StringContent($$"""{"login":"{{IdpFactory.UserLogin}}","password":"{{IdpFactory.UserPassword}}"}""", System.Text.Encoding.UTF8, contentType);

        using var response = await client.PostAsync("/account/login", body, CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task The_sign_out_deletes_the_cookie_and_answers_the_same_without_a_session()
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/account/logout");
        request.Headers.Add("Cookie", await SessionAsync(client));

        using var response = await client.SendAsync(request, CancellationToken.None);
        using var withoutSession = await client.PostAsync("/account/logout", null, CancellationToken.None);

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NoContent), (response.StatusCode, withoutSession.StatusCode));
        // A request of another site arrives without the cookie and must change nothing
        Assert.False(withoutSession.Headers.Contains("Set-Cookie"));
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith("idp-session=; expires=Thu, 01 Jan 1970", cookie, StringComparison.Ordinal);
        Assert.Contains("path=/idp", cookie, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_sign_in_is_rate_limited_per_client()
    {
        await using var limited = factory.WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:SignIn:TokenLimit", "2"));
        using var client = limited.CreateClient();

        var statuses = new List<HttpStatusCode>();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var response = await CodeFlow.SignInAsync(client, IdpFactory.UserLogin, "wrong");
            statuses.Add(response.StatusCode);
        }

        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests], statuses);
    }

    [Fact]
    public async Task A_token_of_the_code_flow_carries_no_scope_and_no_actor()
    {
        using var client = factory.CreateClient();

        var token = new JsonWebToken(await CodeFlow.AccessTokenAsync(client, IdpFactory.UserLogin, IdpFactory.UserPassword));

        Assert.Equal(["clippyjobs-api"], token.Audiences);
        Assert.False(token.TryGetPayloadValue<System.Text.Json.JsonElement>("act", out _));
        Assert.False(token.TryGetPayloadValue<string>("scope", out _));
    }

    /// <summary>The real time plus an offset, so that certificates, keys and the database agree with it.</summary>
    private sealed class ManualClock : TimeProvider
    {
        public TimeSpan Offset { get; set; }

        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Offset;
    }
}
