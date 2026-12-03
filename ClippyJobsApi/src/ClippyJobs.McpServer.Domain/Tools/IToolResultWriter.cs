using ClippyJobs.McpServer.Domain.Api;

namespace ClippyJobs.McpServer.Domain.Tools;

/// <summary>Builds the text of a tool result: compact JSON in a wrapper that marks the content as data (arc42 5.7). A result over the limit is refused, not cut.</summary>
public interface IToolResultWriter
{
    ToolOutput Data(string tool, RawJson data, string notice = ToolNotices.ApiData);

    ToolOutput Data<T>(string tool, T data, string notice = ToolNotices.ApiData);

    ToolOutput Failure(string tool, ToolError failure);
}
