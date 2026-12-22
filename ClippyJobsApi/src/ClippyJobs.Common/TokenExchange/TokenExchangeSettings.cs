using System.ComponentModel.DataAnnotations;

namespace ClippyJobs.Common.TokenExchange;

/// <summary>The <c>TokenExchange</c> section of a host that exchanges tokens (arc42 7.2). A missing or short secret stops the host at start-up.</summary>
public sealed class TokenExchangeSettings
{
    public const string SectionName = "TokenExchange";
    public const int MinClientSecretLength = 32;

    [Required]
    public Uri? TokenEndpoint { get; set; }

    [Required]
    public string ClientId { get; set; } = string.Empty;

    [Required]
    [MinLength(MinClientSecretLength, ErrorMessage = "TokenExchange:ClientSecret must be at least 32 characters.")]
    public string ClientSecret { get; set; } = string.Empty;

    [Required]
    public string Audience { get; set; } = string.Empty;

    [Required]
    public string Scope { get; set; } = string.Empty;
}
