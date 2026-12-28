using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ModelContextProtocol.Protocol;

namespace ClippyJobs.McpServer.Tests;

/// <summary>The server over HTTP with the SDK's client: initialise, list and call tools with the service key and a token, 401 without them.</summary>
public class McpEndpointTests(McpServerFactory factory) : IClassFixture<McpServerFactory>
{
    private static readonly string Token = TestTokens.Create();

    private static StringContent InitializeRequest() => new(
        """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"raw","version":"1"}}}""",
        Encoding.UTF8,
        "application/json");

    private async Task<HttpResponseMessage> PostAsync(string? serviceKey, string? token)
    {
        using var client = factory.CreateHttpClient(serviceKey, token);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = InitializeRequest() };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        return await client.SendAsync(request, CancellationToken.None);
    }

    [Fact]
    public async Task A_client_initialises_lists_the_tools_and_calls_one_with_the_key_and_a_token()
    {
        factory.Api.Json("/agent-status", """{"status":"Ready"}""");
        await using var client = await factory.ConnectAsync(Token);

        var tools = await client.ListToolsAsync(cancellationToken: CancellationToken.None);
        var result = await client.CallToolAsync("get_agent_status", new Dictionary<string, object?>(), cancellationToken: CancellationToken.None);

        Assert.Equal("clippyjobs-mcp", client.ServerInfo?.Name);
        Assert.Equal(12, tools.Count);
        Assert.DoesNotContain(tools, tool => tool.Name.Contains("fairness", StringComparison.Ordinal));
        Assert.Equal("Ready", ToolHarness.Data(result).GetProperty("status").GetString());
        Assert.Contains(factory.Api.Requests, request => request.PathAndQuery == "/agent-status" && request.Authorization == $"Bearer {factory.Idp.IssuedFor(Token)}");
    }

    [Fact]
    public async Task Every_tool_is_marked_read_only_and_not_destructive()
    {
        await using var client = await factory.ConnectAsync(Token);

        var tools = await client.ListToolsAsync(cancellationToken: CancellationToken.None);

        Assert.All(tools, tool =>
        {
            Assert.True(tool.ProtocolTool.Annotations?.ReadOnlyHint, tool.Name);
            Assert.False(tool.ProtocolTool.Annotations?.DestructiveHint, tool.Name);
            Assert.False(tool.ProtocolTool.Annotations?.OpenWorldHint, tool.Name);
        });
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("wrong-key-wrong-key-wrong-key-wrong-key", true)]
    [InlineData(McpServerFactory.ServiceKey + "x", true)]
    [InlineData("", true)]
    [InlineData(McpServerFactory.ServiceKey, false)]
    [InlineData(null, false)]
    public async Task A_request_without_the_service_key_or_without_a_bearer_token_is_unauthorized(string? serviceKey, bool withToken)
    {
        using var response = await PostAsync(serviceKey, withToken ? Token : null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken.None);
        Assert.Equal("auth.unauthenticated", body.GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("Basic dXNlcjpwYXNz")]
    [InlineData("Bearer ")]
    [InlineData("Bearer")]
    public async Task An_authorization_header_that_is_not_a_bearer_token_is_unauthorized(string authorization)
    {
        using var client = factory.CreateHttpClient(McpServerFactory.ServiceKey, token: null);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = InitializeRequest() };
        request.Headers.TryAddWithoutValidation("Authorization", authorization);

        using var response = await client.SendAsync(request, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_raw_initialisation_request_with_the_key_and_a_token_is_answered()
    {
        using var response = await PostAsync(McpServerFactory.ServiceKey, Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("clippyjobs-mcp", await response.Content.ReadAsStringAsync(CancellationToken.None), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_json_rpc_batch_is_rejected_so_one_request_carries_at_most_one_tool_call()
    {
        using var client = factory.CreateHttpClient(McpServerFactory.ServiceKey, Token);
        var call = """{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"get_agent_status","arguments":{}}}""";
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = new StringContent($"[{call},{call}]", Encoding.UTF8, "application/json") };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        var before = factory.Api.Requests.Count;

        using var response = await client.SendAsync(request, CancellationToken.None);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, factory.Api.Requests.Count);
    }

    [Fact]
    public async Task Health_answers_without_a_key_and_without_calling_the_api()
    {
        using var client = factory.CreateClient();
        var before = factory.Api.Requests.Count;

        using var response = await client.GetAsync(new Uri("/health", UriKind.Relative), CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(before, factory.Api.Requests.Count);
    }

    [Fact]
    public async Task A_call_with_arguments_that_do_not_match_the_schema_is_a_tool_error()
    {
        await using var client = await factory.ConnectAsync(Token);

        var result = await client.CallToolAsync("get_posting", new Dictionary<string, object?> { ["id"] = "not-a-guid" }, cancellationToken: CancellationToken.None);

        Assert.True(result.IsError);
        Assert.DoesNotContain(factory.Api.Requests, request => request.PathAndQuery.Contains("not-a-guid", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Tool_calls_are_logged_with_the_tool_the_status_and_the_correlation_id()
    {
        factory.Api.Json("/screening-runs", "[]");
        await using var client = await factory.ConnectAsync(Token);

        await client.CallToolAsync("list_screening_runs", new Dictionary<string, object?>(), cancellationToken: CancellationToken.None);

        var entry = factory.LogSink.Events.Last(logEvent => logEvent.Properties.TryGetValue("Tool", out var tool) && tool.ToString() == "\"list_screening_runs\"");
        Assert.Equal("\"ok\"", entry.Properties["Status"].ToString());
        Assert.True(entry.Properties.ContainsKey("CorrelationId"));
    }

    [Fact]
    public async Task A_tool_result_is_a_single_text_block_with_the_data_wrapper()
    {
        factory.Api.Json("/job-postings", """[{"id":"1","title":"Backend"}]""");
        await using var client = await factory.ConnectAsync(Token);

        var result = await client.CallToolAsync("list_postings", new Dictionary<string, object?>(), cancellationToken: CancellationToken.None);

        var block = Assert.IsType<TextContentBlock>(Assert.Single(result.Content));
        var root = JsonDocument.Parse(block.Text).RootElement;
        Assert.Equal("clippyjobs.data", root.GetProperty("kind").GetString());
        Assert.Equal("list_postings", root.GetProperty("tool").GetString());
        Assert.Equal("Backend", root.GetProperty("data")[0].GetProperty("title").GetString());
    }
}
