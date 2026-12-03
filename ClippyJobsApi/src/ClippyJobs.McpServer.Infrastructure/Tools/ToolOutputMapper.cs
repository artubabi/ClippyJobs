using ClippyJobs.McpServer.Domain.Tools;
using ModelContextProtocol.Protocol;

namespace ClippyJobs.McpServer.Infrastructure.Tools;

public static class ToolOutputMapper
{
    public static CallToolResult ToResult(this ToolOutput output) =>
        new() { Content = [new TextContentBlock { Text = output.Text }], IsError = output.IsError ? true : null };

    public static async Task<CallToolResult> ToResult(this Task<ToolOutput> output) => (await output).ToResult();
}
