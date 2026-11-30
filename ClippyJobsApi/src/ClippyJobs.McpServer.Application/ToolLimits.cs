using System.ComponentModel.DataAnnotations;

namespace ClippyJobs.McpServer.Application;

/// <summary>The result limit of the <c>Mcp</c> configuration section (arc42 7.2, 8.4.4).</summary>
public sealed class ToolLimits
{
    public const string SectionName = "Mcp";

    [Range(4000, 1_000_000)]
    public int MaxResultCharacters { get; set; } = 32_000;
}
