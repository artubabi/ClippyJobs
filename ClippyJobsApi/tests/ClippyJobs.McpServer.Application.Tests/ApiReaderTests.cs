using System.Net;
using System.Text.Json;
using ClippyJobs.McpServer.Domain;

namespace ClippyJobs.McpServer.Application.Tests;

public class ApiReaderTests
{
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, null, "auth.unauthenticated")]
    [InlineData(HttpStatusCode.Forbidden, null, "auth.forbidden")]
    [InlineData(HttpStatusCode.NotFound, "job_posting.not_found", "job_posting.not_found")]
    [InlineData(HttpStatusCode.NotFound, null, "not_found")]
    [InlineData(HttpStatusCode.TooManyRequests, null, "rate_limit.exceeded")]
    [InlineData(HttpStatusCode.InternalServerError, null, "upstream_error")]
    [InlineData(HttpStatusCode.BadGateway, null, "upstream_error")]
    [InlineData(HttpStatusCode.UnprocessableEntity, "validation.failed", "validation.failed")]
    [InlineData(HttpStatusCode.BadRequest, null, "upstream_rejected")]
    public async Task A_failed_answer_becomes_the_matching_tool_error(HttpStatusCode status, string? apiCode, string expected)
    {
        var api = new FakeRecruiterApi().Fails("x", status, apiCode);

        var output = await new ApiReader(api, FakeRecruiterApi.Results()).GetAsync("tool", "x", CancellationToken.None);

        Assert.True(output.IsError);
        var error = JsonDocument.Parse(output.Text).RootElement.GetProperty("error");
        Assert.Equal(expected, error.GetProperty("code").GetString());
        Assert.Equal((int)status, error.GetProperty("status").GetInt32());
    }

    [Theory]
    [InlineData(ApiOutcome.TooLarge, "upstream_response_too_large")]
    [InlineData(ApiOutcome.Unavailable, "upstream_unavailable")]
    public async Task A_transport_problem_becomes_the_matching_tool_error_without_status(ApiOutcome outcome, string expected)
    {
        var api = new FakeRecruiterApi().Answers("x", new ApiResponse(outcome, null, null, null));

        var output = await new ApiReader(api, FakeRecruiterApi.Results()).GetAsync("tool", "x", CancellationToken.None);

        var error = JsonDocument.Parse(output.Text).RootElement.GetProperty("error");
        Assert.Equal(expected, error.GetProperty("code").GetString());
        Assert.False(error.TryGetProperty("status", out _));
    }

    [Fact]
    public async Task Forbidden_fields_never_reach_the_result_and_the_projection_runs_on_the_cleaned_body()
    {
        var api = new FakeRecruiterApi().Json("x", """{"id":1,"sanitizedText":"secret cv","list":[{"pdf":"AAAA","name":"a"}]}""");

        var output = await new ApiReader(api, FakeRecruiterApi.Results()).GetAsync("tool", "x", CancellationToken.None);

        Assert.DoesNotContain("secret cv", output.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("AAAA", output.Text, StringComparison.Ordinal);
        Assert.Contains("\"name\":\"a\"", output.Text, StringComparison.Ordinal);
    }
}
