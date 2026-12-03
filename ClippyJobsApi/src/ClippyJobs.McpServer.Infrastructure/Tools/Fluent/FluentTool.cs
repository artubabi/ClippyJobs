using System.Text.Json;
using System.Text.Json.Nodes;
using ClippyJobs.McpServer.Domain.Tools;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ClippyJobs.McpServer.Infrastructure.Tools.Fluent;

/// <summary>A read-only tool whose name, description and input schema come from its definition, not from attributes. The SDK lists and calls it like any other tool.</summary>
public sealed class FluentTool : McpServerTool
{
    private readonly IReadOnlyList<ToolArgument> _arguments;
    private readonly Func<IServiceProvider, ToolArguments, CancellationToken, Task<ToolOutput>> _handler;

    public FluentTool(string name, string description, IReadOnlyList<ToolArgument> arguments, Func<IServiceProvider, ToolArguments, CancellationToken, Task<ToolOutput>> handler)
    {
        _arguments = arguments;
        _handler = handler;
        ProtocolTool = new Tool
        {
            Name = name,
            Description = description,
            InputSchema = JsonSerializer.SerializeToElement(InputSchema(arguments)),
            Annotations = new ToolAnnotations { ReadOnlyHint = true, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
        };
    }

    public override Tool ProtocolTool { get; }

    public override IReadOnlyList<object> Metadata { get; } = [];

    public override async ValueTask<CallToolResult> InvokeAsync(RequestContext<CallToolRequestParams> request, CancellationToken cancellationToken = default)
    {
        var output = await _handler(request.Services!, new ToolArguments(_arguments, request.Params?.Arguments), cancellationToken);
        return output.ToResult();
    }

    private static JsonObject InputSchema(IReadOnlyList<ToolArgument> arguments)
    {
        var properties = new JsonObject();
        foreach (var argument in arguments)
        {
            properties[argument.Name] = argument.ToSchema();
        }

        var schema = new JsonObject { ["type"] = "object", ["properties"] = properties };
        var required = arguments.Where(argument => argument.Required).Select(argument => (JsonNode)argument.Name).ToList();
        if (required.Count > 0)
        {
            schema["required"] = new JsonArray([.. required]);
        }

        return schema;
    }
}
