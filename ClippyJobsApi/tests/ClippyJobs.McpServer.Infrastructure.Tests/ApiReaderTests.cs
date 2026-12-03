using System.Net;
using System.Text.Json;
using ClippyJobs.McpServer.Application;
using ClippyJobs.McpServer.Domain.Api;
using ClippyJobs.McpServer.Infrastructure.Api;
using ClippyJobs.McpServer.Infrastructure.Json;
using Microsoft.Extensions.Options;

namespace ClippyJobs.McpServer.Infrastructure.Tests;

public class ApiReaderTests
{
    private static ApiReader Reader(ApiResponse response) =>
        new(new FixedApi(response), new JsonResponseProjector(), new JsonToolResultWriter(Options.Create(new ToolLimits())));

    private static ApiResponse Ok(string json) => new(ApiOutcome.Success, HttpStatusCode.OK, new RawJson(json), null);

    [Fact]
    public async Task A_successful_read_removes_the_forbidden_fields_before_anything_else()
    {
        var read = await Reader(Ok("""{"title":"Dev","cvText":"secret"}""")).ReadAsync("tool", "x", CancellationToken.None);

        Assert.Equal("""{"title":"Dev"}""", read.Body!.Text.Replace(" ", string.Empty, StringComparison.Ordinal));
        Assert.Null(read.Error);
    }

    [Fact]
    public async Task A_projection_runs_on_the_cleaned_body_and_the_result_is_written_as_data()
    {
        var output = await Reader(Ok("""{"title":"Dev","cvText":"secret"}""")).GetAsync("tool", "x", CancellationToken.None, body => new RawJson($"{{\"shaped\":{body.Text}}}"));

        Assert.False(output.IsError);
        var data = JsonDocument.Parse(output.Text).RootElement.GetProperty("data");
        Assert.Equal("Dev", data.GetProperty("shaped").GetProperty("title").GetString());
        Assert.DoesNotContain("secret", output.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_answer_is_written_as_the_failure_the_domain_maps_it_to()
    {
        var output = await Reader(new ApiResponse(ApiOutcome.Failed, HttpStatusCode.Forbidden, null, null)).GetAsync("tool", "x", CancellationToken.None);

        Assert.True(output.IsError);
        Assert.Equal("auth.forbidden", JsonDocument.Parse(output.Text).RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    private sealed class FixedApi(ApiResponse response) : IRecruiterApi
    {
        public Task<ApiResponse> GetAsync(string relativePath, CancellationToken cancellationToken) => Task.FromResult(response);
    }
}
