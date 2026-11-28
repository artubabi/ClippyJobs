using ClippyJobs.Core.Application.Dashboard;

namespace ClippyJobs.Api.Endpoints;

public static class DashboardEndpoints
{
    public static IEndpointRouteBuilder MapDashboard(this IEndpointRouteBuilder app)
    {
        app.MapRecruiterGroup().MapGet("/dashboard", async (DashboardQueryService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.GetAsync(cancellationToken)));

        return app;
    }
}
