using ClippyJobs.TestSupport;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using ClippyJobs.McpServer.Api;
using ClippyJobs.McpServer.Api.Security;
using ClippyJobs.McpServer.Infrastructure.Security;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Serilog.Events;

namespace ClippyJobs.McpServer.Tests;

/// <summary>The service key comparison, the token that never reaches logs or results, and the start-up checks.</summary>
public class HygieneTests
{
    [Fact]
    public async Task The_request_token_the_exchanged_token_and_the_secret_never_appear_in_logs_or_tool_results()
    {
        var sentinel = TestTokens.Create("sentinel");
        await using var factory = new McpServerFactory();
        factory.Api.Json("/job-postings", """[{"id":"1"}]""");
        factory.Api.Json("/agent-status", """{"code":"auth.forbidden"}""", HttpStatusCode.Forbidden);
        factory.Api.Json("/dashboard", """{"code":"auth.unauthenticated"}""", HttpStatusCode.Unauthorized);
        factory.Api.Json("/screening-runs", """{"code":"unexpected_error"}""", HttpStatusCode.InternalServerError);
        await using var client = await factory.ConnectAsync(sentinel);

        var texts = new List<string>();
        foreach (var tool in new[] { "list_postings", "get_agent_status", "get_budget_status", "list_screening_runs" })
        {
            var result = await client.CallToolAsync(tool, new Dictionary<string, object?>(), cancellationToken: CancellationToken.None);
            texts.Add(ToolHarness.Text(result));
        }

        texts.Add(ToolHarness.Text(await client.CallToolAsync("search_docs", new Dictionary<string, object?> { ["query"] = "token" }, cancellationToken: CancellationToken.None)));

        var exchanged = factory.Idp.IssuedFor(sentinel);
        string[] parts = [.. sentinel.Split('.'), .. exchanged.Split('.'), McpServerFactory.ClientSecret];
        Assert.Contains(factory.Api.Requests, request => request.Authorization == $"Bearer {exchanged}");
        Assert.DoesNotContain(factory.Api.Requests, request => request.Authorization == $"Bearer {sentinel}");
        Assert.All(texts, text => Assert.All(parts, part => Assert.DoesNotContain(part, text, StringComparison.Ordinal)));
        var events = factory.LogSink.Events;
        Assert.NotEmpty(events);
        Assert.Contains(events, logEvent => logEvent.Level <= LogEventLevel.Debug);
        Assert.All(events, logEvent => Assert.All(parts, part => Assert.DoesNotContain(part, Render(logEvent), StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Logs_carry_no_arguments_and_no_results()
    {
        await using var factory = new McpServerFactory();
        factory.Api.Json("/job-postings", """[{"title":"RESULT-MARKER-91"}]""");
        await using var client = await factory.ConnectAsync(TestTokens.Create());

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
        var exception = StartupFailure.Of(() =>
        {
            using var factory = new KeyFactory(key);
            using var server = factory.Server;
        });

        var validation = Assert.IsType<OptionsValidationException>(exception.GetBaseException());
        Assert.Contains("ServiceApiKey", validation.Message, StringComparison.Ordinal);
        if (!string.IsNullOrEmpty(key))
        {
            Assert.DoesNotContain(key, validation.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(null, 8443)]
    [InlineData("", 8443)]
    [InlineData("9443", 9443)]
    [InlineData("9443;9444", 9443)]
    public void The_health_probe_asks_over_https(string? ports, int expected) =>
        Assert.Equal(new Uri($"https://localhost:{expected}/health"), HealthProbe.Address(ports));

    [Fact]
    public void The_rate_limit_partition_is_the_verified_subject_and_unidentified_without_one()
    {
        var verified = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "recruiter")], "Bearer")),
        };
        var noSubject = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([], "Bearer")) };
        var anonymous = new DefaultHttpContext();

        Assert.Equal("sub:recruiter", RecruiterPartition.KeyFor(verified));
        Assert.Equal(RecruiterPartition.Unidentified, RecruiterPartition.KeyFor(noSubject));
        Assert.Equal(RecruiterPartition.Unidentified, RecruiterPartition.KeyFor(anonymous));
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
