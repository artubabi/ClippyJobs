using System.Net;
using System.Text.Json.Nodes;
using ClippyJobs.McpServer.Domain;
using Microsoft.Extensions.Options;

namespace ClippyJobs.McpServer.Application.Tests;

public sealed class FakeRecruiterApi : IRecruiterApi
{
    private readonly Dictionary<string, ApiResponse> _responses = new(StringComparer.Ordinal);

    public List<string> Requests { get; } = [];

    public FakeRecruiterApi Json(string path, string json)
    {
        _responses[path] = new ApiResponse(ApiOutcome.Success, HttpStatusCode.OK, JsonNode.Parse(json), null);
        return this;
    }

    public FakeRecruiterApi Fails(string path, HttpStatusCode status, string? code = null)
    {
        _responses[path] = new ApiResponse(ApiOutcome.Failed, status, null, code);
        return this;
    }

    public FakeRecruiterApi Answers(string path, ApiResponse response)
    {
        _responses[path] = response;
        return this;
    }

    public Task<ApiResponse> GetAsync(string relativePath, CancellationToken cancellationToken)
    {
        Requests.Add(relativePath);
        return Task.FromResult(_responses.GetValueOrDefault(relativePath) ?? new ApiResponse(ApiOutcome.Failed, HttpStatusCode.NotFound, null, "not_found"));
    }

    public static ToolOutputFactory Results(int maxResultCharacters = 32_000) =>
        new(Options.Create(new ToolLimits { MaxResultCharacters = maxResultCharacters }));
}
