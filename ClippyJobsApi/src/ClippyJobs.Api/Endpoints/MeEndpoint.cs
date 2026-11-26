using System.Security.Claims;
using ClippyJobs.Api.Authentication;

namespace ClippyJobs.Api.Endpoints;

public static class MeEndpoint
{
    public static IEndpointRouteBuilder MapMe(this IEndpointRouteBuilder app)
    {
        app.MapRecruiterGroup().MapGet("/me", (ClaimsPrincipal user) =>
            new MeResponse([.. user.FindAll(AuthenticationSetup.RoleClaimType).Select(claim => claim.Value)]));
        return app;
    }

    public sealed record MeResponse(IReadOnlyCollection<string> Roles);
}
