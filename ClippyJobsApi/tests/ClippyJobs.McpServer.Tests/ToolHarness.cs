using System.Text.Json;
using ClippyJobs.Common.Correlation;
using ClippyJobs.McpServer.Api;
using ClippyJobs.McpServer.Security;
using ClippyJobs.McpServer.Tools;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;

namespace ClippyJobs.McpServer.Tests;

/// <summary>Runs the tools in-process against a <see cref="FakeApi"/>, without the MCP transport.</summary>
public sealed class ToolHarness
{
    public const string Token = "recruiter-token";
    public const string CorrelationId = "corr-123";

    public ToolHarness(int maxResultCharacters = 32_000, int maxApiResponseBytes = 1024 * 1024)
    {
        Settings = Options.Create(new McpServerSettings
        {
            ServiceApiKey = new string('k', 32),
            MaxResultCharacters = maxResultCharacters,
            MaxApiResponseBytes = maxApiResponseBytes,
        });
        var httpContext = new DefaultHttpContext();
        RecruiterTokenAccessor.Store(httpContext, Token);
        var accessor = new HttpContextAccessor { HttpContext = httpContext };
        var client = new HttpClient(Api.CreateHandler()) { BaseAddress = new Uri("http://api.test/") };
        Results = new ToolResults(Settings);
        Tool = new ApiTool(new ClippyJobsApiClient(client, new RecruiterTokenAccessor(accessor), new FixedCorrelation(), Settings, NullLogger<ClippyJobsApiClient>.Instance), Results);
    }

    public FakeApi Api { get; } = new();

    public IOptions<McpServerSettings> Settings { get; }

    public ToolResults Results { get; }

    public ApiTool Tool { get; }

    public static string Text(CallToolResult result) => Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;

    public static JsonElement Data(CallToolResult result)
    {
        Assert.NotEqual(true, result.IsError);
        var root = JsonDocument.Parse(Text(result)).RootElement;
        Assert.Equal("clippyjobs.data", root.GetProperty("kind").GetString());
        Assert.False(string.IsNullOrEmpty(root.GetProperty("notice").GetString()));
        return root.GetProperty("data");
    }

    public static JsonElement Error(CallToolResult result)
    {
        Assert.True(result.IsError);
        var root = JsonDocument.Parse(Text(result)).RootElement;
        Assert.Equal("clippyjobs.error", root.GetProperty("kind").GetString());
        return root.GetProperty("error");
    }

    private sealed class FixedCorrelation : ICorrelationIdAccessor
    {
        public string? CorrelationId => ToolHarness.CorrelationId;
    }
}
