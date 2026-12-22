using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using ClippyJobs.Common.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;

namespace ClippyJobs.McpServer.Api.Security;

/// <summary>The identity provider the MCP server validates recruiter tokens against (arc42 7.2, 8.3). Issuer, signature, lifetime and role like the API, but an audience and a scope of its own (ADR-019).</summary>
public sealed class McpAuthenticationSettings
{
    public const string SectionName = "Mcp";

    [Required]
    public string Authority { get; set; } = string.Empty;

    [Required]
    public string Audience { get; set; } = "clippyjobs-mcp";

    [Required]
    public string Scope { get; set; } = "mcp:read";

    public bool RequireHttpsMetadata { get; set; } = true;
}

public static class McpAuthenticationSetup
{
    public const string RoleClaimType = "role";
    public const string SubjectClaimType = "sub";
    public const string ScopeClaimType = "scope";
    public const string RecruiterRole = "Recruiter";

    public static IServiceCollection AddMcpAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<McpAuthenticationSettings>()
            .Bind(configuration.GetSection(McpAuthenticationSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<McpAuthenticationSettings>>((bearer, settings) =>
            {
                bearer.Authority = settings.Value.Authority;
                bearer.Audience = settings.Value.Audience;
                bearer.RequireHttpsMetadata = settings.Value.RequireHttpsMetadata;
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters.RoleClaimType = RoleClaimType;
                bearer.TokenValidationParameters.NameClaimType = SubjectClaimType;
                bearer.TokenValidationParameters.ClockSkew = TokenClockSkew.Allowed;
            });
        return services;
    }

    /// <summary>The <c>scope</c> claim is one space-separated list (RFC 9068).</summary>
    public static bool HasScope(ClaimsPrincipal user, string scope) =>
        user.FindAll(ScopeClaimType).Any(claim => claim.Value.Split(' ').Contains(scope, StringComparer.Ordinal));
}
