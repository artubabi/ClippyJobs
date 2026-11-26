using ClippyJobs.Core.Domain.Exceptions;

namespace ClippyJobs.Core.Domain.Tests.Exceptions;

public class FriendlyExceptionTests
{
    [Fact]
    public void Preserves_code_and_defaults_to_422()
    {
        var exception = new FriendlyException("job_posting.no_mandatory_requirement");

        Assert.Equal("job_posting.no_mandatory_requirement", exception.Code);
        Assert.Equal(422, exception.StatusCode);
        Assert.Empty(exception.Errors);
    }

    [Fact]
    public void Preserves_custom_status_and_field_errors()
    {
        var errors = new Dictionary<string, string[]> { ["title"] = ["required"] };

        var exception = new FriendlyException("some.code", 418, errors);

        Assert.Equal(418, exception.StatusCode);
        Assert.Equal(["required"], exception.Errors["title"]);
    }

    [Fact]
    public void Uses_code_as_message()
    {
        Assert.Equal("some.code", new FriendlyException("some.code").Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Rejects_blank_code(string code)
    {
        Assert.ThrowsAny<ArgumentException>(() => new FriendlyException(code));
    }

    [Fact]
    public void NotFoundException_is_404()
    {
        var exception = new NotFoundException("job_posting.not_found");

        Assert.Equal("job_posting.not_found", exception.Code);
        Assert.Equal(404, exception.StatusCode);
    }

    [Fact]
    public void ConflictException_is_409()
    {
        var exception = new ConflictException("job_posting.already_published");

        Assert.Equal("job_posting.already_published", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public void ValidationFailedException_is_400_with_fixed_code_and_errors()
    {
        var errors = new Dictionary<string, string[]> { ["title"] = ["required"] };

        var exception = new ValidationFailedException(errors);

        Assert.Equal("validation_failed", exception.Code);
        Assert.Equal(400, exception.StatusCode);
        Assert.Equal(["required"], exception.Errors["title"]);
    }
}
