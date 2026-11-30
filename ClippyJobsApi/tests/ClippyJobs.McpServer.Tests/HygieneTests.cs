using System.Net;
using System.Security.Cryptography;
using System.Text;
using ClippyJobs.McpServer.Security;
using Microsoft.Extensions.Options;
using Serilog.Events;

namespace ClippyJobs.McpServer.Tests;

/// <summary>The service key comparison, the token that never reaches logs or results, and the start-up checks.</summary>
public class HygieneTests
{
    [Fact]
    public void The_service_key_matches_only_the_exact_key()
    {
        var key = new ServiceKey("0123456789abcdef0123456789abcdef");

        Assert.True(key.Matches("0123456789abcdef0123456789abcdef"));
        Assert.False(key.Matches("0123456789abcdef0123456789abcdeF"));
        Assert.False(key.Matches("0123456789abcdef0123456789abcde"));
        Assert.False(key.Matches("0123456789abcdef0123456789abcdef0"));
        Assert.False(key.Matches(string.Empty));
        Assert.False(key.Matches(null));
    }

    [Fact]
    public void The_service_key_is_compared_in_constant_time_on_hashes_of_equal_length()
    {
        var source = File.ReadAllText(SourcePath("Security", "ServiceKey.cs"));

        Assert.Contains("CryptographicOperations.FixedTimeEquals", source, StringComparison.Ordinal);
        Assert.Contains("SHA256.HashData", source, StringComparison.Ordinal);
        Assert.DoesNotContain("==", source.Replace("=>", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain(".Equals(", source, StringComparison.Ordinal);
        Assert.Equal(SHA256.HashSizeInBytes, SHA256.HashData(Encoding.UTF8.GetBytes("short")).Length);
    }

    [Fact]
    public async Task A_sentinel_token_never_appears_in_logs_or_tool_results()
    {
        var sentinel = TestTokens.WithoutSignature("sentinel", "SENTINEL-TOKEN-7f3a9c");
        await using var factory = new McpServerFactory();
        factory.Api.Json("/job-postings", """[{"id":"1"}]""");
        factory.Api.Json("/agent-status", """{"code":"auth.forbidden"}""", HttpStatusCode.Forbidden);
        factory.Api.Json("/dashboard", """{"code":"auth.unauthenticated"}""", HttpStatusCode.Unauthorized);
        factory.Api.Json("/fairness-audits", """{"code":"unexpected_error"}""", HttpStatusCode.InternalServerError);
        await using var client = await factory.ConnectAsync(sentinel);

        var texts = new List<string>();
        foreach (var tool in new[] { "list_postings", "get_agent_status", "get_budget_status", "list_fairness_audits", "list_screening_runs" })
        {
            var result = await client.CallToolAsync(tool, new Dictionary<string, object?>(), cancellationToken: CancellationToken.None);
            texts.Add(ToolHarness.Text(result));
        }

        texts.Add(ToolHarness.Text(await client.CallToolAsync("search_docs", new Dictionary<string, object?> { ["query"] = "token" }, cancellationToken: CancellationToken.None)));

        Assert.Contains(factory.Api.Requests, request => request.Authorization == $"Bearer {sentinel}");
        Assert.All(texts, text => Assert.DoesNotContain("SENTINEL-TOKEN", text, StringComparison.Ordinal));
        var events = factory.LogSink.Events;
        Assert.NotEmpty(events);
        Assert.Contains(events, logEvent => logEvent.Level <= LogEventLevel.Debug);
        Assert.All(events, logEvent => Assert.DoesNotContain("SENTINEL-TOKEN", Render(logEvent), StringComparison.Ordinal));
    }

    [Fact]
    public async Task Logs_carry_no_arguments_and_no_results()
    {
        await using var factory = new McpServerFactory();
        factory.Api.Json("/job-postings", """[{"title":"RESULT-MARKER-91"}]""");
        await using var client = await factory.ConnectAsync("a.b.c");

        await client.CallToolAsync("list_postings", new Dictionary<string, object?>(), cancellationToken: CancellationToken.None);
        await client.CallToolAsync("search_docs", new Dictionary<string, object?> { ["query"] = "ARGUMENT-MARKER-42 budget" }, cancellationToken: CancellationToken.None);

        Assert.All(factory.LogSink.Events, logEvent =>
        {
            Assert.DoesNotContain("RESULT-MARKER-91", Render(logEvent), StringComparison.Ordinal);
            Assert.DoesNotContain("ARGUMENT-MARKER-42", Render(logEvent), StringComparison.OrdinalIgnoreCase);
        });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("too-short-key-0123456789abcdef")]
    public void A_missing_or_short_service_key_stops_the_server(string? key)
    {
        using var factory = new KeyFactory(key);

        var exception = Assert.ThrowsAny<Exception>(() => factory.Server);

        var validation = Assert.IsType<OptionsValidationException>(exception.GetBaseException());
        Assert.Contains("ServiceApiKey", validation.Message, StringComparison.Ordinal);
        if (!string.IsNullOrEmpty(key))
        {
            Assert.DoesNotContain(key, validation.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_rate_limit_partition_is_the_subject_of_the_unvalidated_token()
    {
        Assert.Equal("sub:recruiter", RecruiterPartition.KeyFor(TestTokens.WithoutSignature("recruiter")));
        Assert.Equal("sub:recruiter", RecruiterPartition.KeyFor(TestTokens.WithoutSignature("recruiter", "forged-signature")));
        Assert.Equal(RecruiterPartition.Unidentified, RecruiterPartition.KeyFor("not-a-jwt"));
        Assert.Equal(RecruiterPartition.Unidentified, RecruiterPartition.KeyFor(TestTokens.WithoutSignature(string.Empty)));
        Assert.Equal(RecruiterPartition.Unidentified, RecruiterPartition.KeyFor((string?)null));
    }

    private static string Render(LogEvent logEvent) =>
        string.Join('\n', logEvent.RenderMessage(System.Globalization.CultureInfo.InvariantCulture), string.Join(';', logEvent.Properties.Select(property => $"{property.Key}={property.Value}")), logEvent.Exception?.ToString() ?? string.Empty);

    private static string SourcePath(string folder, string file)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "src", "ClippyJobs.McpServer.Api", folder, file);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException(file);
    }

    private sealed class KeyFactory(string? key) : McpServerFactory
    {
        protected override IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string> { ["Mcp:ServiceApiKey"] = key ?? string.Empty };
    }
}
