using ClippyJobs.TestSupport;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace ClippyJobs.McpServer.Tests;

/// <summary>The API never gets the token of the MCP request, only the one the identity provider exchanged it for (ADR-019).</summary>
public class TokenExchangeTests
{
    private static async Task<JsonElement> CallFailingAsync(McpServerFactory factory)
    {
        await using var client = await factory.ConnectAsync(TestTokens.Create());
        return ToolHarness.Error(await client.CallToolAsync("get_agent_status", new Dictionary<string, object?>(), cancellationToken: CancellationToken.None));
    }

    [Fact]
    public async Task Tool_calls_with_one_token_share_one_exchange_and_send_only_the_exchanged_token()
    {
        await using var factory = new McpServerFactory();
        factory.Api.Json("/agent-status", """{"status":"Ready"}""");
        var token = TestTokens.Create();
        await using var client = await factory.ConnectAsync(token);

        for (var call = 0; call < 3; call++)
        {
            await client.CallToolAsync("get_agent_status", new Dictionary<string, object?>(), cancellationToken: CancellationToken.None);
        }

        var exchange = Assert.Single(factory.Idp.Exchanges);
        Assert.Equal(("clippyjobs-mcp", McpServerFactory.ClientSecret), (exchange["client_id"], exchange["client_secret"]));
        Assert.Equal((token, "clippyjobs-api", "api:read"), (exchange["subject_token"], exchange["audience"], exchange["scope"]));
        Assert.Equal(3, factory.Api.Requests.Count);
        Assert.All(factory.Api.Requests, request => Assert.Equal($"Bearer {factory.Idp.IssuedFor(token)}", request.Authorization));
    }

    [Fact]
    public async Task A_token_the_identity_provider_refuses_is_the_sign_in_error_without_an_api_call()
    {
        await using var factory = new McpServerFactory();
        factory.Idp.Failure = () => new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("""{"error":"invalid_grant"}""", Encoding.UTF8, "application/json") };

        var error = await CallFailingAsync(factory);

        Assert.Equal("auth.unauthenticated", error.GetProperty("code").GetString());
        Assert.Empty(factory.Api.Requests);
    }

    [Fact]
    public async Task A_failing_identity_provider_is_unavailable_and_the_next_call_tries_again()
    {
        await using var factory = new McpServerFactory();
        factory.Api.Json("/agent-status", """{"status":"Ready"}""");
        factory.Idp.Failure = () => new HttpResponseMessage(HttpStatusCode.InternalServerError);
        await using var client = await factory.ConnectAsync(TestTokens.Create());

        var failed = await client.CallToolAsync("get_agent_status", new Dictionary<string, object?>(), cancellationToken: CancellationToken.None);
        factory.Idp.Failure = null;
        var recovered = await client.CallToolAsync("get_agent_status", new Dictionary<string, object?>(), cancellationToken: CancellationToken.None);

        Assert.Equal("upstream_unavailable", ToolHarness.Error(failed).GetProperty("code").GetString());
        Assert.Equal("Ready", ToolHarness.Data(recovered).GetProperty("status").GetString());
        Assert.Single(factory.Api.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData("too-short-secret-0123456789")]
    public void A_missing_or_short_client_secret_stops_the_server(string secret)
    {
        var exception = StartupFailure.Of(() =>
        {
            using var factory = new SecretFactory(secret);
            using var server = factory.Server;
        });

        Assert.Contains("ClientSecret", Assert.IsType<OptionsValidationException>(exception.GetBaseException()).Message, StringComparison.Ordinal);
    }

    private sealed class SecretFactory(string secret) : McpServerFactory
    {
        protected override IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string> { ["TokenExchange:ClientSecret"] = secret };
    }
}
