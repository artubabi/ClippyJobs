using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace ClippyJobs.IdentityProvider.Tests;

/// <summary>The steps of the authorization code flow with PKCE, as the application in the browser does them. The client must not follow redirects.</summary>
public static class CodeFlow
{
    public const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";

    public static string Challenge { get; } = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier)));

    public static Task<HttpResponseMessage> SignInAsync(HttpClient client, string login, string password) =>
        client.PostAsJsonAsync("/account/login", new { login, password }, CancellationToken.None);

    /// <summary>The cookie as the browser sends it back.</summary>
    public static string CookieOf(HttpResponseMessage signIn) => Assert.Single(signIn.Headers.GetValues("Set-Cookie")).Split(';')[0];

    public static async Task<string> SessionAsync(HttpClient client, string login, string password)
    {
        using var response = await SignInAsync(client, login, password);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return CookieOf(response);
    }

    /// <param name="changes">Parameters to replace; null removes one.</param>
    public static async Task<HttpResponseMessage> AuthorizeAsync(HttpClient client, string? cookie, IReadOnlyList<(string Name, string? Value)>? changes = null)
    {
        var parameters = Apply(
            new Dictionary<string, string?>
            {
                ["response_type"] = "code",
                ["client_id"] = IdpFactory.PublicClient,
                ["redirect_uri"] = IdpFactory.RedirectUri,
                ["state"] = "state-1",
                ["code_challenge"] = Challenge,
                ["code_challenge_method"] = "S256",
            },
            changes);
        using var request = new HttpRequestMessage(HttpMethod.Get, QueryHelpers.AddQueryString("/connect/authorize", parameters));
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        return await client.SendAsync(request, CancellationToken.None);
    }

    public static string CodeOf(HttpResponseMessage authorization)
    {
        Assert.Equal(HttpStatusCode.Redirect, authorization.StatusCode);
        Assert.StartsWith(IdpFactory.RedirectUri + "?", authorization.Headers.Location!.OriginalString, StringComparison.Ordinal);
        var query = QueryHelpers.ParseQuery(authorization.Headers.Location.Query);
        Assert.Equal("state-1", query["state"]);
        return Assert.Single(query["code"])!;
    }

    public static async Task<string> CodeAsync(HttpClient client, string cookie)
    {
        using var response = await AuthorizeAsync(client, cookie);
        return CodeOf(response);
    }

    public static Task<HttpResponseMessage> RedeemAsync(HttpClient client, string code, IReadOnlyList<(string Name, string? Value)>? changes = null) =>
        client.PostAsync(
            "/connect/token",
            new FormUrlEncodedContent(Apply(
                new Dictionary<string, string?>
                {
                    ["grant_type"] = "authorization_code",
                    ["client_id"] = IdpFactory.PublicClient,
                    ["redirect_uri"] = IdpFactory.RedirectUri,
                    ["code"] = code,
                    ["code_verifier"] = Verifier,
                },
                changes)),
            CancellationToken.None);

    /// <summary>The whole flow up to the token response.</summary>
    public static async Task<HttpResponseMessage> TokenAsync(HttpClient client, string login, string password) =>
        await RedeemAsync(client, await CodeAsync(client, await SessionAsync(client, login, password)));

    public static async Task<string> AccessTokenAsync(HttpClient client, string login, string password)
    {
        using var response = await TokenAsync(client, login, password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await TokenRequests.ReadJsonAsync(response)).GetProperty("access_token").GetString()!;
    }

    private static Dictionary<string, string?> Apply(Dictionary<string, string?> parameters, IReadOnlyList<(string Name, string? Value)>? changes)
    {
        foreach (var (name, value) in changes ?? [])
        {
            parameters.Remove(name);
            if (value is not null)
            {
                parameters[name] = value;
            }
        }

        return parameters;
    }
}
