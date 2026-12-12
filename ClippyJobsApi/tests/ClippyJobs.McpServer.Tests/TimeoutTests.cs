using System.Diagnostics;
using System.Text;

namespace ClippyJobs.McpServer.Tests;

/// <summary>A request that takes longer than <c>Mcp:RequestTimeoutSeconds</c> is cut off, also while the API call is still running.</summary>
public class TimeoutTests
{
    [Fact]
    public async Task A_slow_tool_call_ends_at_the_request_timeout()
    {
        await using var factory = new SlowFactory();
        factory.Api.Json("/agent-status", """{"status":"Ready"}""");
        factory.Api.Delay = TimeSpan.FromSeconds(10);
        using var client = factory.CreateHttpClient(McpServerFactory.ServiceKey, TestTokens.Create());
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"get_agent_status","arguments":{}}}""", Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        var stopwatch = Stopwatch.StartNew();

        string body;
        try
        {
            using var response = await client.SendAsync(request, CancellationToken.None);
            body = $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync(CancellationToken.None)}";
        }
        catch (HttpRequestException)
        {
            // The answer stream had started (server-sent events) and was aborted by the time-out.
            body = "aborted";
        }

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(8), $"took {stopwatch.Elapsed}");
        Assert.DoesNotContain("Ready", body, StringComparison.Ordinal);
        Assert.True(body is "aborted" || body.StartsWith("504", StringComparison.Ordinal), body);
    }

    private sealed class SlowFactory : McpServerFactory
    {
        protected override IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string> { ["Mcp:RequestTimeoutSeconds"] = "1" };
    }
}
