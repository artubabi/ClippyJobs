using System.Net.Http.Json;
using System.Text.Json;

namespace ClippyJobs.IdentityProvider.Tests;

public static class TokenRequests
{
    public static Task<HttpResponseMessage> PasswordAsync(HttpClient client, string login, string password) =>
        client.PostAsync(
            "/connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "password",
                ["username"] = login,
                ["password"] = password,
            }),
            CancellationToken.None);

    public static Task<HttpResponseMessage> ClientCredentialsAsync(HttpClient client, string clientId, string secret) =>
        client.PostAsync(
            "/connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = clientId,
                ["client_secret"] = secret,
            }),
            CancellationToken.None);

    public static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken.None));
}
