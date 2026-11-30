using System.Text.Json.Nodes;
using ClippyJobs.McpServer.Infrastructure.Json;

namespace ClippyJobs.McpServer.Infrastructure.Tests;

public class ForbiddenFieldFilterTests
{
    [Fact]
    public void Forbidden_fields_are_removed_at_any_depth_and_in_any_case()
    {
        var node = JsonNode.Parse("""{"id":1,"SanitizedText":"cv","items":[{"pdf":"x","name":"a","nested":{"canaryToken":"c","keep":true}}]}""");

        var result = ForbiddenFieldFilter.Remove(node)!.ToJsonString();

        Assert.Equal("""{"id":1,"items":[{"name":"a","nested":{"keep":true}}]}""", result);
    }

    [Fact]
    public void A_scalar_passes_unchanged()
    {
        Assert.Equal("text", ForbiddenFieldFilter.Remove(JsonValue.Create("text"))!.GetValue<string>());
        Assert.Null(ForbiddenFieldFilter.Remove(null));
    }
}
