using System.Text.Json;
using ClippyJobs.Common.Correlation;
using ClippyJobs.McpServer.Application;
using ClippyJobs.McpServer.Domain.Documentation;
using ClippyJobs.McpServer.Domain.Security;
using ClippyJobs.McpServer.Domain.Tools;
using ClippyJobs.McpServer.Infrastructure.Api;
using ClippyJobs.McpServer.Infrastructure.Json;
using ClippyJobs.McpServer.Infrastructure.Security;
using ModelContextProtocol.Protocol;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ClippyJobs.McpServer.Tests;

/// <summary>Runs the tools in-process against a <see cref="FakeApi"/>, without the MCP transport.</summary>
public sealed class ToolHarness
{
    public const string Token = "recruiter-token";
    public const string ExchangedToken = "exchanged-recruiter-token";
    public const string CorrelationId = "corr-123";

    public ToolHarness(int maxResultCharacters = 32_000, int maxApiResponseBytes = 1024 * 1024)
    {
        Limits = Options.Create(new ToolLimits { MaxResultCharacters = maxResultCharacters });
        var apiSettings = Options.Create(new ApiClientSettings { MaxApiResponseBytes = maxApiResponseBytes });
        var httpContext = new DefaultHttpContext();
        RecruiterTokenAccessor.Store(httpContext, Token);
        var accessor = new HttpContextAccessor { HttpContext = httpContext };
        var client = new HttpClient(Api.CreateHandler()) { BaseAddress = new Uri("http://api.test/") };
        var writer = new JsonToolResultWriter(Limits);
        var projector = new JsonResponseProjector();
        _writer = writer;
        var reader = new ApiReader(new ClippyJobsApiClient(client, new RecruiterTokenAccessor(accessor), new FakeExchange(), new FixedCorrelation(), apiSettings, NullLogger<ClippyJobsApiClient>.Instance), projector, writer);
        Postings = new PostingReadService(reader);
        Pipeline = new PipelineReadService(reader, new JsonPipelineReader(), projector, writer);
        Screening = new ScreeningReadService(reader, projector, writer);
        Fairness = new FairnessReadService(reader, projector);
    }

    private readonly IToolResultWriter _writer;

    public FakeApi Api { get; } = new();

    public IOptions<ToolLimits> Limits { get; }

    public PostingReadService Postings { get; }

    public PipelineReadService Pipeline { get; }

    public ScreeningReadService Screening { get; }

    public FairnessReadService Fairness { get; }

    public DocumentationReadService Docs(IDocumentationIndex index) => new(index, _writer, Limits);

    public static string Text(ToolOutput result) => result.Text;

    public static string Text(CallToolResult result) => Text(Output(result));

    public static JsonElement Data(CallToolResult result) => Data(Output(result));

    public static JsonElement Error(CallToolResult result) => Error(Output(result));

    private static ToolOutput Output(CallToolResult result) => new(Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text, result.IsError == true);

    public static JsonElement Data(ToolOutput result)
    {
        Assert.False(result.IsError);
        var root = JsonDocument.Parse(Text(result)).RootElement;
        Assert.Equal("clippyjobs.data", root.GetProperty("kind").GetString());
        Assert.False(string.IsNullOrEmpty(root.GetProperty("notice").GetString()));
        return root.GetProperty("data");
    }

    public static JsonElement Error(ToolOutput result)
    {
        Assert.True(result.IsError);
        var root = JsonDocument.Parse(Text(result)).RootElement;
        Assert.Equal("clippyjobs.error", root.GetProperty("kind").GetString());
        return root.GetProperty("error");
    }

    private sealed class FakeExchange : IApiTokenExchange
    {
        public Task<string> ForApiAsync(string subjectToken, CancellationToken cancellationToken) => Task.FromResult($"exchanged-{subjectToken}");
    }

    private sealed class FixedCorrelation : ICorrelationIdAccessor
    {
        public string? CorrelationId => ToolHarness.CorrelationId;
    }
}
