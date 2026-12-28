using ClippyJobs.Api.Authentication;

namespace ClippyJobs.Api.Endpoints;

public static class EndpointGroupExtensions
{
    public static RouteGroupBuilder MapRecruiterGroup(this IEndpointRouteBuilder app, string prefix = "") =>
        app.MapGroup(prefix).RequireAuthorization(PolicyNames.Recruiter);

    public static RouteGroupBuilder MapAgentGroup(this IEndpointRouteBuilder app, string prefix = "/agent") =>
        app.MapGroup(prefix).RequireAuthorization(PolicyNames.Agent);

    public static RouteGroupBuilder MapAuditorGroup(this IEndpointRouteBuilder app, string prefix = "") =>
        app.MapGroup(prefix).RequireAuthorization(PolicyNames.Auditor);

    public static RouteGroupBuilder MapPublicGroup(this IEndpointRouteBuilder app, string prefix = "/public") =>
        app.MapGroup(prefix).AllowAnonymous();
}
