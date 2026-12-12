using System.Net;
using System.Text;

namespace ClippyJobs.McpServer.Tests;

/// <summary>The MCP server validates the recruiter's token itself (arc42 8.3): a token that fails any check is <c>401</c> before an API call is made.</summary>
public class TokenValidationTests(McpServerFactory factory) : IClassFixture<McpServerFactory>
{
    public static TheoryData<string, string> InvalidTokens => new()
    {
        { "expired", TestTokens.Create(lifetime: TimeSpan.FromMinutes(-5)) },
        { "wrong issuer", TestTokens.Create(issuer: "https://other-idp.local/") },
        { "wrong audience", TestTokens.Create(audience: "clippyjobs-other") },
        { "foreign signature", TestTokens.Create(foreignKey: true) },
        { "alg none", TestTokens.WithoutSignature("recruiter") },
        { "forged signature", TestTokens.WithoutSignature("recruiter", "forged-signature") },
        { "no role", TestTokens.Create(roles: []) },
        { "agent role only", TestTokens.Create(roles: ["Agent"]) },
        { "not a jwt", "not-a-jwt" },
    };

    [Theory]
    [MemberData(nameof(InvalidTokens))]
    public async Task An_invalid_token_is_unauthorized_and_reaches_no_api_call(string reason, string token)
    {
        var before = factory.Api.Requests.Count;

        using var response = await PostInitializeAsync(token);

        Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, reason);
        Assert.Equal(before, factory.Api.Requests.Count);
    }

    [Fact]
    public async Task A_valid_recruiter_token_is_accepted()
    {
        using var response = await PostInitializeAsync(TestTokens.Create());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_recruiter_who_also_has_another_role_is_accepted()
    {
        using var response = await PostInitializeAsync(TestTokens.Create(roles: ["Agent", "Recruiter"]));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<HttpResponseMessage> PostInitializeAsync(string token)
    {
        using var client = factory.CreateHttpClient(McpServerFactory.ServiceKey, token);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(
                """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"raw","version":"1"}}}""",
                Encoding.UTF8,
                "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        return await client.SendAsync(request, CancellationToken.None);
    }
}
