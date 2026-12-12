using System.Net;

namespace ClippyJobs.McpServer.Tests;

/// <summary>One token bucket per recruiter (the <c>sub</c> of the token): an empty bucket is <c>429</c> for that recruiter only.</summary>
public class RateLimitTests
{
    private static readonly string Alice = TestTokens.Create("alice");
    private static readonly string Bob = TestTokens.Create("bob");

    [Fact]
    public async Task An_empty_bucket_stops_that_recruiter_only()
    {
        await using var factory = new LimitedFactory();

        var alice = new List<HttpStatusCode>();
        for (var attempt = 0; attempt < 4; attempt++)
        {
            alice.Add(await InitializeAsync(factory, Alice));
        }

        var bob = await InitializeAsync(factory, Bob);

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], alice);
        Assert.Equal(HttpStatusCode.OK, bob);
    }

    [Fact]
    public async Task The_sdk_client_sees_the_limit_as_an_error()
    {
        await using var factory = new LimitedFactory();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            await InitializeAsync(factory, Alice);
        }

        await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            await using var client = await factory.ConnectAsync(Alice);
        });
    }

    [Fact]
    public async Task The_ceiling_caps_all_requests_whichever_recruiter_sends_them()
    {
        await using var factory = new CeilingFactory();

        var statuses = new List<HttpStatusCode>();
        for (var attempt = 0; attempt < 4; attempt++)
        {
            statuses.Add(await InitializeAsync(factory, TestTokens.Create($"recruiter-{attempt}")));
        }

        using var health = await factory.CreateClient().GetAsync(new Uri("/health", UriKind.Relative), CancellationToken.None);

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], statuses);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }

    private static async Task<HttpStatusCode> InitializeAsync(McpServerFactory factory, string token)
    {
        using var client = factory.CreateHttpClient(McpServerFactory.ServiceKey, token);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(
                """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"raw","version":"1"}}}""",
                System.Text.Encoding.UTF8,
                "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        using var response = await client.SendAsync(request, CancellationToken.None);
        return response.StatusCode;
    }

    [Fact]
    public async Task Forged_subjects_cannot_choose_a_bucket_and_cost_no_slot()
    {
        await using var factory = new LimitedFactory();

        var forged = new List<HttpStatusCode>();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            forged.Add(await InitializeAsync(factory, TestTokens.WithoutSignature("alice", $"forged-{attempt}")));
        }

        var alice = await InitializeAsync(factory, Alice);

        Assert.All(forged, status => Assert.Equal(HttpStatusCode.Unauthorized, status));
        Assert.Equal(HttpStatusCode.OK, alice);
    }

    private sealed class LimitedFactory : McpServerFactory
    {
        protected override IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string>
        {
            ["RateLimiting:McpTools:TokenLimit"] = "3",
            ["RateLimiting:McpTools:TokensPerPeriod"] = "1",
            ["RateLimiting:McpTools:ReplenishmentPeriodSeconds"] = "3600",
        };
    }

    private sealed class CeilingFactory : McpServerFactory
    {
        protected override IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string>
        {
            ["RateLimiting:McpTotal:TokenLimit"] = "3",
            ["RateLimiting:McpTotal:TokensPerPeriod"] = "1",
            ["RateLimiting:McpTotal:ReplenishmentPeriodSeconds"] = "3600",
        };
    }
}
