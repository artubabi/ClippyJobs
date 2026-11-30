using System.Text.Json.Nodes;
using ClippyJobs.McpServer.Infrastructure.Json;

namespace ClippyJobs.McpServer.Infrastructure.Tests;

public class JsonShapeTests
{
    [Fact]
    public void Only_listed_fields_are_copied_also_inside_arrays_and_nested_shapes()
    {
        var node = JsonNode.Parse("""[{"id":1,"secret":"x","latestAssessment":{"score":80,"rationale":"long"}}]""");
        var shape = new JsonShape(new Dictionary<string, JsonShape?>
        {
            ["id"] = null,
            ["latestAssessment"] = new JsonShape(new Dictionary<string, JsonShape?> { ["score"] = null }),
        });

        var result = shape.Apply(node)!.ToJsonString();

        Assert.Equal("""[{"id":1,"latestAssessment":{"score":80}}]""", result);
    }

    [Fact]
    public void A_leaf_field_never_carries_an_object()
    {
        var shape = new JsonShape(new Dictionary<string, JsonShape?> { ["flags"] = null, ["owner"] = null });

        var result = shape.Apply(JsonNode.Parse("""{"flags":["a","b"],"owner":{"name":"x"}}"""))!.ToJsonString();

        Assert.Equal("""{"flags":["a","b"],"owner":null}""", result);
    }

    [Fact]
    public void A_projection_of_a_scalar_is_null()
    {
        Assert.Null(new JsonShape(new Dictionary<string, JsonShape?>()).Apply(JsonValue.Create(1)));
    }
}
