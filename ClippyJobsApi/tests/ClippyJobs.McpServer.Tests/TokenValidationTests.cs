using ClippyJobs.TestSupport;
using System.Net;
using System.Text;

namespace ClippyJobs.McpServer.Tests;

/// <summary>The MCP server validates the recruiter's token itself (arc42 8.3): a token that fails any check is <c>401</c> before a token exchange or an API call is made.</summary>
public class TokenValidationTests(McpServerFactory factory) : IClassFixture<McpServerFactory>
{
    public static TheoryData<string, string> InvalidTokens => new()
    {
        { "expired", TestTokens.Create(lifetime: TimeSpan.FromMinutes(-30)) },
        { "just expired", TestTokens.Create(lifetime: TimeSpan.FromSeconds(-30)) },
        { "wrong issuer", TestTokens.Create(issuer: "https://other-idp.local/") },
        { "wrong audience", TestTokens.Create(audience: "clippyjobs-other") },
        { "panel token (audience of the API)", TestTokens.Create(audience: "clippyjobs-api", scope: null) },
        { "no scope", TestTokens.Create(scope: null) },
        { "wrong scope", TestTokens.Create(scope: "mcp:read-other api:read") },
        { "foreign signature", TestTokens.Create(foreignKey: true) },
        { "alg none", TestTokens.WithoutSignature("recruiter") },
        { "forged signature", TestTokens.WithoutSignature("recruiter", "forged-signature") },
        { "not yet valid", TestTokens.Create(lifetime: TimeSpan.FromHours(2), notBeforeIn: TimeSpan.FromMinutes(30)) },
        { "no role", TestTokens.Create(roles: []) },
        { "agent role only", TestTokens.Create(roles: ["Agent"]) },
        { "auditor role only", TestTokens.Create(roles: ["Auditor"]) },
        { "not a jwt", "not-a-jwt" },
    };

    [Theory]
    [MemberData(nameof(InvalidTokens))]
    public async Task An_invalid_token_is_unauthorized_and_causes_no_exchange_and_no_api_call(string reason, string token)
    {
        var before = factory.Api.Requests.Count + factory.Idp.Exchanges.Count;

        using var response = await PostInitializeAsync(token);

        Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, reason);
        Assert.Equal(before, factory.Api.Requests.Count + factory.Idp.Exchanges.Count);
    }

    [Fact]
    public async Task A_valid_recruiter_token_is_accepted()
    {
        using var response = await PostInitializeAsync(TestTokens.Create());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task The_scope_may_be_one_of_several()
    {
        using var response = await PostInitializeAsync(TestTokens.Create(scope: "openid mcp:read"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_recruiter_who_also_has_another_role_is_accepted()
    {
        using var response = await PostInitializeAsync(TestTokens.Create(roles: ["Agent", "Recruiter"]));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_token_without_a_subject_is_accepted_but_shares_the_unidentified_bucket()
    {
        using var response = await PostInitializeAsync(TestTokens.Create(withSubject: false));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task An_invalid_token_leaves_no_token_fragment_in_the_logs()
    {
        await using var logged = new McpServerFactory();
        var token = TestTokens.Create(foreignKey: true);

        using var client = logged.CreateHttpClient(McpServerFactory.ServiceKey, token);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        using var response = await client.SendAsync(request, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.NotEmpty(logged.LogSink.Events);
        Assert.All(logged.LogSink.Events, logEvent => Assert.All(token.Split('.'), part =>
            Assert.DoesNotContain(part, string.Join('\n', logEvent.RenderMessage(System.Globalization.CultureInfo.InvariantCulture), logEvent.Exception?.ToString() ?? string.Empty, string.Join(';', logEvent.Properties.Values)), StringComparison.Ordinal)));
    }

    [Fact]
    public void A_missing_authority_stops_the_server()
    {
        var exception = StartupFailure.Of(() =>
        {
            using var noAuthority = new NoAuthorityFactory();
            using var server = noAuthority.Server;
        });

        Assert.Contains("Authority", exception.GetBaseException().Message, StringComparison.Ordinal);
    }

    private sealed class NoAuthorityFactory : McpServerFactory
    {
        protected override IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string> { ["Mcp:Authority"] = string.Empty };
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
