using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClippyJobs.McpServer.Infrastructure.Tools.Fluent;

/// <summary>The arguments of one tool call, read by the names the tool declared. A missing required argument or one of the wrong type is an <see cref="ArgumentException"/> or a <see cref="JsonException"/>, which the tool call filter turns into <c>invalid_arguments</c>.</summary>
public sealed class ToolArguments(IReadOnlyList<ToolArgument> declared, IDictionary<string, JsonElement>? supplied)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public Guid Id(string name) => TryRead<Guid>(name, out var value) ? value : throw Missing(name);

    public Guid? OptionalId(string name) => TryRead<Guid>(name, out var value) ? value : null;

    public string Text(string name) => TryRead<string>(name, out var value) ? value : throw Missing(name);

    public string? OptionalText(string name) => TryRead<string>(name, out var value) ? value : null;

    public int Number(string name) =>
        TryRead<int>(name, out var value) ? value : declared.Single(argument => argument.Name == name).Default!.GetValue<int>();

    public TEnum? OptionalEnum<TEnum>(string name)
        where TEnum : struct, Enum => TryRead<TEnum>(name, out var value) ? value : null;

    private static ArgumentException Missing(string name) => new($"The argument '{name}' is required.", name);

    private bool TryRead<T>(string name, out T value)
    {
        value = default!;
        if (supplied is null || !supplied.TryGetValue(name, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return false;
        }

        value = element.Deserialize<T>(Json)!;
        return true;
    }
}
