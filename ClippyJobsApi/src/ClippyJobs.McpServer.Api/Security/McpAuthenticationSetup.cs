using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;

namespace ClippyJobs.McpServer.Api.Security;

/// <summary>The identity provider the MCP server validates recruiter tokens against (arc42 7.2, 8.3). Same checks as the API: issuer, signature, lifetime, audience and role.</summary>
public sealed class McpAuthenticationSettings
{
    public const string SectionName = "Mcp";

    [Required]
    public string Authority { get; set; } = string.Empty;

    [Required]
    public string Audience { get; set; } = "clippyjobs-api";

    public bool RequireHttpsMetadata { get; set; } = true;
}

public static class McpAuthenticationSetup
{
    public const string RoleClaimType = "role";
    public const string SubjectClaimType = "sub";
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
            });
        return services;
    }
}
