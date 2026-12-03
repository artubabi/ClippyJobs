using System.Net;
using ClippyJobs.McpServer.Domain.Api;
using ClippyJobs.McpServer.Domain.Tools;

namespace ClippyJobs.McpServer.Domain.Tests;

public class ToolErrorTests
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
    public void A_failed_answer_keeps_its_status_and_becomes_the_matching_code(HttpStatusCode status, string? apiCode, string expected)
    {
        var error = ToolError.Of(new ApiResponse(ApiOutcome.Failed, status, null, apiCode));

        Assert.Equal(expected, error.Code);
        Assert.Equal((int)status, error.Status);
    }

    [Theory]
    [InlineData(ApiOutcome.TooLarge, "upstream_response_too_large")]
    [InlineData(ApiOutcome.Unavailable, "upstream_unavailable")]
    public void A_transport_problem_has_a_code_and_no_status(ApiOutcome outcome, string expected)
    {
        var error = ToolError.Of(new ApiResponse(outcome, null, null, null));

        Assert.Equal(expected, error.Code);
        Assert.Null(error.Status);
    }

    [Fact]
    public void An_unknown_document_lists_the_documents_and_an_unknown_section_the_sections()
    {
        Assert.Contains("a.md, b.md", ToolError.UnknownDocument(["a.md", "b.md"]).Message, StringComparison.Ordinal);
        Assert.Contains("One | Two", ToolError.UnknownSection("a.md", ["One", "Two"]).Message, StringComparison.Ordinal);
    }
}
