using System.Net;
using ClippyJobs.McpServer.Domain.Api;

namespace ClippyJobs.McpServer.Application.Tests;

public class ApiReaderTests
{
    [Fact]
    public async Task A_successful_read_removes_the_forbidden_fields_before_anything_else()
    {
        var reader = new ApiReader(new FakeRecruiterApi().Ok("x", "body"), new StubProjector(), new RecordingWriter());

        var read = await reader.ReadAsync("tool", "x", CancellationToken.None);

        Assert.Equal("clean(body)", read.Body!.Text);
        Assert.Null(read.Error);
    }

    [Fact]
    public async Task A_projection_runs_on_the_cleaned_body_and_the_result_is_written_as_data()
    {
        var reader = new ApiReader(new FakeRecruiterApi().Ok("x", "body"), new StubProjector(), new RecordingWriter());

        var output = await reader.GetAsync("tool", "x", CancellationToken.None, body => new RawJson($"shaped[{body.Text}]"));

        Assert.Equal("data:tool:shaped[clean(body)]", output.Text);
    }

    [Fact]
    public async Task A_failed_answer_is_written_as_the_failure_the_domain_maps_it_to()
    {
        var reader = new ApiReader(new FakeRecruiterApi().Fails("x", HttpStatusCode.Forbidden), new StubProjector(), new RecordingWriter());

        var output = await reader.GetAsync("tool", "x", CancellationToken.None);

        Assert.True(output.IsError);
        Assert.Equal("error:tool:auth.forbidden", output.Text);
    }
}
