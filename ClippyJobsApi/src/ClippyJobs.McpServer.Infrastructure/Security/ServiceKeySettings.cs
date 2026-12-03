using System.ComponentModel.DataAnnotations;

namespace ClippyJobs.McpServer.Infrastructure.Security;

/// <summary>The service key of the <c>Mcp</c> configuration section (arc42 7.2). A missing or short key stops the server at start-up.</summary>
public sealed class ServiceKeySettings
{
    public const string SectionName = "Mcp";
    public const int MinServiceApiKeyLength = 32;

    [Required]
    [MinLength(MinServiceApiKeyLength, ErrorMessage = "Mcp:ServiceApiKey (MCP_SERVICE_API_KEY) must be at least 32 characters.")]
    public string ServiceApiKey { get; set; } = string.Empty;
}
