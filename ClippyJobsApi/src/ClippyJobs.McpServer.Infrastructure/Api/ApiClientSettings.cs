using System.ComponentModel.DataAnnotations;

namespace ClippyJobs.McpServer.Infrastructure.Api;

/// <summary>The API client's part of the <c>Mcp</c> configuration section (arc42 7.2).</summary>
public sealed class ApiClientSettings
{
    public const string SectionName = "Mcp";

    [Required]
    public Uri ApiBaseUrl { get; set; } = new("https://api:8443/");

    [Range(1024, 16 * 1024 * 1024)]
    public int MaxApiResponseBytes { get; set; } = 1024 * 1024;
}
