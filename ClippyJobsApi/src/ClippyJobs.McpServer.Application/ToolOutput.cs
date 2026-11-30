namespace ClippyJobs.McpServer.Application;

/// <summary>The result of one tool as text: the JSON wrapper of <see cref="ToolOutputFactory"/>, and whether it is an error.</summary>
public sealed record ToolOutput(string Text, bool IsError);
