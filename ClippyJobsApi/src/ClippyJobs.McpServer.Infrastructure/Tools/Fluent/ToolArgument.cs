using System.Text.Json.Nodes;

namespace ClippyJobs.McpServer.Infrastructure.Tools.Fluent;

/// <summary>One argument of a tool: what a client sees in the input schema, and what the tool reads when it is called.</summary>
public sealed record ToolArgument(
    string Name,
    string Description,
    ArgumentKind Kind,
    bool Required,
    JsonNode? Default = null,
    int? Minimum = null,
    int? Maximum = null,
    int? MaxLength = null,
    IReadOnlyList<string>? Values = null)
{
    public static ToolArgument Id(string name, string description) => new(name, description, ArgumentKind.Identifier, true);

    public static ToolArgument OptionalId(string name, string description) => new(name, description, ArgumentKind.Identifier, false);

    public static ToolArgument Text(string name, string description, int maxLength) => new(name, description, ArgumentKind.Text, true, MaxLength: maxLength);

    public static ToolArgument OptionalText(string name, string description, int maxLength) => new(name, description, ArgumentKind.Text, false, MaxLength: maxLength);

    public static ToolArgument Number(string name, string description, int defaultValue, int minimum, int maximum) =>
        new(name, description, ArgumentKind.Number, false, JsonValue.Create(defaultValue), minimum, maximum);

    public static ToolArgument OptionalEnum<TEnum>(string name, string description)
        where TEnum : struct, Enum =>
        new(name, description, ArgumentKind.Enum, false, Values: [.. Enum.GetNames<TEnum>()]);

    /// <summary>The property of the input schema. The members come in a fixed order, so the schema reads the same as before.</summary>
    public JsonObject ToSchema()
    {
        var schema = new JsonObject { ["description"] = Description };
        var optional = !Required && Default is null;
        schema["type"] = (Kind, optional) switch
        {
            (ArgumentKind.Number, _) => "integer",
            (_, true) => new JsonArray("string", "null"),
            _ => "string",
        };

        if (Kind == ArgumentKind.Identifier)
        {
            schema["format"] = "uuid";
        }

        if (Values is not null)
        {
            schema["enum"] = new JsonArray([.. Values.Select(value => (JsonNode?)value), null]);
        }

        if (!Required)
        {
            schema["default"] = Default?.DeepClone();
        }

        AddNumber(schema, "minimum", Minimum);
        AddNumber(schema, "maximum", Maximum);
        AddNumber(schema, "maxLength", MaxLength);
        return schema;
    }

    private static void AddNumber(JsonObject schema, string name, int? value)
    {
        if (value is not null)
        {
            schema[name] = value;
        }
    }
}

public enum ArgumentKind
{
    Identifier,
    Text,
    Number,
    Enum,
}
