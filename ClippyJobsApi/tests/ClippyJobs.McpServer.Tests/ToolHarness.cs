using System.Text.Json;
using ClippyJobs.Common.Correlation;
using ClippyJobs.McpServer.Api.Security;
using ClippyJobs.McpServer.Application;
using ClippyJobs.McpServer.Domain.Documentation;
using ClippyJobs.McpServer.Infrastructure;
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

    private readonly ToolOutputFactory _results;

    public ToolHarness(int maxResultCharacters = 32_000, int maxApiResponseBytes = 1024 * 1024)
    {
        Limits = Options.Create(new ToolLimits { MaxResultCharacters = maxResultCharacters });
        var apiSettings = Options.Create(new ApiClientSettings { MaxApiResponseBytes = maxApiResponseBytes });
        var httpContext = new DefaultHttpContext();
        RecruiterTokenAccessor.Store(httpContext, Token);
        var accessor = new HttpContextAccessor { HttpContext = httpContext };
        var client = new HttpClient(Api.CreateHandler()) { BaseAddress = new Uri("http://api.test/") };
        _results = new ToolOutputFactory(Limits);
        var reader = new ApiReader(new ClippyJobsApiClient(client, new RecruiterTokenAccessor(accessor), new FixedCorrelation(), apiSettings, NullLogger<ClippyJobsApiClient>.Instance), _results);
        Postings = new PostingReadService(reader);
        Pipeline = new PipelineReadService(reader, _results);
        Screening = new ScreeningReadService(reader, _results);
        Fairness = new FairnessReadService(reader);
    }

    public FakeApi Api { get; } = new();

    public IOptions<ToolLimits> Limits { get; }

    public PostingReadService Postings { get; }

    public PipelineReadService Pipeline { get; }

    public ScreeningReadService Screening { get; }

    public FairnessReadService Fairness { get; }

    public DocumentationReadService Docs(DocumentationLibrary library) => new(library, _results, Limits);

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
