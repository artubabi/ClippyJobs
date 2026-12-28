using ClippyJobs.Common.Authentication;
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
                bearer.TokenValidationParameters.ClockSkew = TokenClockSkew.Allowed;
            });

        services.AddSingleton<IAuthorizationHandler, ReadOnlyForDelegatedTokensHandler>();
        services.AddAuthorizationBuilder()
            .AddPolicy(PolicyNames.Recruiter, policy => policy.RequireRole(PolicyNames.Recruiter).AddRequirements(new ReadOnlyForDelegatedTokensRequirement()))
            .AddPolicy(PolicyNames.Agent, policy => policy.RequireRole(PolicyNames.Agent).AddRequirements(new ReadOnlyForDelegatedTokensRequirement()))
            .AddPolicy(PolicyNames.Auditor, policy => policy.RequireRole(PolicyNames.Auditor).AddRequirements(new ReadOnlyForDelegatedTokensRequirement()))
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().AddRequirements(new ReadOnlyForDelegatedTokensRequirement()).Build());

        return services;
    }
}
