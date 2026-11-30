using System.ComponentModel.DataAnnotations;

namespace ClippyJobs.McpServer.Api;

/// <summary>The host's part of the <c>Mcp</c> configuration section (arc42 7.2, limits in 8.4.4). The API client and the result limit have their own classes.</summary>
public sealed class McpServerSettings
{
    public const string SectionName = "Mcp";
    public const int MinServiceApiKeyLength = 32;

    [Required]
    [MinLength(MinServiceApiKeyLength, ErrorMessage = "Mcp:ServiceApiKey (MCP_SERVICE_API_KEY) must be at least 32 characters.")]
    public string ServiceApiKey { get; set; } = string.Empty;

    [Range(1, 600)]
    public int RequestTimeoutSeconds { get; set; } = 30;
}
