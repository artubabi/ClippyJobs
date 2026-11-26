using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Api.Authentication;

public static class AuthenticationSetup
{
    public const string RoleClaimType = "role";
    public const string SubjectClaimType = "sub";

    public static IServiceCollection AddClippyJobsAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<JwtSettings>(configuration.GetSection("Jwt"));
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtSettings>>((bearer, jwt) =>
            {
                bearer.Authority = jwt.Value.Authority;
                bearer.Audience = jwt.Value.Audience;
                bearer.RequireHttpsMetadata = jwt.Value.RequireHttpsMetadata;
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters.RoleClaimType = RoleClaimType;
                bearer.TokenValidationParameters.NameClaimType = SubjectClaimType;
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(PolicyNames.Recruiter, policy => policy.RequireRole(PolicyNames.Recruiter))
            .AddPolicy(PolicyNames.Agent, policy => policy.RequireRole(PolicyNames.Agent))
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        return services;
    }
}
