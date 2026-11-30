using System.ComponentModel.DataAnnotations;

namespace ClippyJobs.McpServer;

/// <summary>The <c>Mcp</c> configuration section (arc42 7.2, limits in 8.4.4).</summary>
public sealed class McpServerSettings
{
    public const string SectionName = "Mcp";
    public const int MinServiceApiKeyLength = 32;

    [Required]
    [MinLength(MinServiceApiKeyLength, ErrorMessage = "Mcp:ServiceApiKey (MCP_SERVICE_API_KEY) must be at least 32 characters.")]
    public string ServiceApiKey { get; set; } = string.Empty;

    [Required]
    public Uri ApiBaseUrl { get; set; } = new("http://api:8080/");

    [Range(4000, 1_000_000)]
    public int MaxResultCharacters { get; set; } = 32_000;

    [Range(1, 600)]
    public int RequestTimeoutSeconds { get; set; } = 30;

    [Range(1024, 16 * 1024 * 1024)]
    public int MaxApiResponseBytes { get; set; } = 1024 * 1024;
}
