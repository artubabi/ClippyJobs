using ClippyJobs.McpServer.Domain.Documentation;

namespace ClippyJobs.McpServer.Domain.Tests;

public class ErrorCodeSyntaxTests
{
    [Theory]
    [InlineData("job_posting.not_found", true)]
    [InlineData("upstream_error", true)]
    [InlineData("cv2.encrypted", true)]
    [InlineData("", false)]
    [InlineData("Upper.case", false)]
    [InlineData("1starts.with_digit", false)]
    [InlineData("double..dot", false)]
    [InlineData("trailing.", false)]
    [InlineData("has space", false)]
    public void An_error_code_is_dot_separated_lower_case_parts(string code, bool valid)
    {
        Assert.Equal(valid, ErrorCodeSyntax.IsValid(code));
    }

    [Fact]
    public void An_error_code_has_a_maximum_length()
    {
        Assert.False(ErrorCodeSyntax.IsValid(new string('a', ErrorCodeSyntax.MaxLength + 1)));
    }
}
