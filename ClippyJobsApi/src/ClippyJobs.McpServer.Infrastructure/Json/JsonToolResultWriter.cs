using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;
using ClippyJobs.McpServer.Application;
using ClippyJobs.McpServer.Domain.Api;
using ClippyJobs.McpServer.Domain.Tools;
using Microsoft.Extensions.Options;

namespace ClippyJobs.McpServer.Infrastructure.Json;

/// <summary>
/// Compact JSON in a wrapper that marks it as data, capped at <see cref="ToolLimits.MaxResultCharacters"/> (arc42 5.7).
/// Text from the system is JSON-encoded inside <c>data</c>, so nothing in it can leave the wrapper.
/// </summary>
public sealed class JsonToolResultWriter(IOptions<ToolLimits> limits) : IToolResultWriter
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        WriteIndented = false,
    };

    public ToolOutput Data(string tool, RawJson data, string notice = ToolNotices.ApiData) => Wrap(tool, JsonNode.Parse(data.Text), notice);

    public ToolOutput Data<T>(string tool, T data, string notice = ToolNotices.ApiData) => Wrap(tool, JsonSerializer.SerializeToNode(data, Json), notice);

    public ToolOutput Failure(string tool, ToolError failure)
    {
        var details = new JsonObject { ["code"] = failure.Code, ["message"] = failure.Message };
        if (failure.Status is not null)
        {
            details["status"] = failure.Status;
        }

        var text = new JsonObject { ["kind"] = "clippyjobs.error", ["tool"] = tool, ["error"] = details }.ToJsonString(Json);
        return new ToolOutput(text, true);
    }

    private ToolOutput Wrap(string tool, JsonNode? data, string notice)
    {
        var text = new JsonObject
        {
            ["kind"] = "clippyjobs.data",
            ["tool"] = tool,
            ["notice"] = notice,
            ["data"] = data,
        }.ToJsonString(Json);

        return text.Length <= limits.Value.MaxResultCharacters
            ? new ToolOutput(text, false)
            : Failure(
                tool,
                new ToolError(
                    "result_too_large",
                    $"The result has {text.Length} characters, more than the limit of {limits.Value.MaxResultCharacters}. Ask for less, for example one posting, one stage or one application."));
    }
}
