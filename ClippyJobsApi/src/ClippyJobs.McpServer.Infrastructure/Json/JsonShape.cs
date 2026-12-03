using System.Text.Json.Nodes;

namespace ClippyJobs.McpServer.Infrastructure.Json;

/// <summary>
/// An allow-list projection of a JSON object: only the listed fields are copied (a field with a nested shape is projected in turn, also inside
/// arrays), everything else is dropped. <see cref="Excluded"/> names the fields that are left out on purpose, so a contract test can tell a
/// deliberate omission from a new field nobody has decided on.
/// </summary>
public sealed class JsonShape(IReadOnlyDictionary<string, JsonShape?> fields, IReadOnlySet<string>? excluded = null)
{
    public IReadOnlyDictionary<string, JsonShape?> Fields { get; } = fields;

    public IReadOnlySet<string> Excluded { get; } = excluded ?? new HashSet<string>();

    public JsonNode? Apply(JsonNode? node) => node switch
    {
        JsonArray array => new JsonArray([.. array.Select(Apply)]),
        JsonObject obj => Pick(obj),
        _ => null,
    };

    private JsonObject Pick(JsonObject source)
    {
        var target = new JsonObject();
        foreach (var (name, shape) in Fields)
        {
            if (source.TryGetPropertyValue(name, out var value))
            {
                target[name] = shape is null ? Scalar(value) : shape.Apply(value);
            }
        }

        return target;
    }

    // A leaf field carries a value or a list of values, never an object: a nested object needs its own shape.
    private static JsonNode? Scalar(JsonNode? value) => value switch
    {
        JsonObject => null,
        JsonArray array => new JsonArray([.. array.Select(Scalar)]),
        _ => value?.DeepClone(),
    };
}
