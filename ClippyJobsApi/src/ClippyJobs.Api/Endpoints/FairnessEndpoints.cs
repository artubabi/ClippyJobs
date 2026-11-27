using ClippyJobs.Core.Application.Fairness;

namespace ClippyJobs.Api.Endpoints;

public static class FairnessEndpoints
{
    public static IEndpointRouteBuilder MapFairness(this IEndpointRouteBuilder app)
    {
        var group = app.MapRecruiterGroup("/fairness-audits");

        group.MapGet("/", async (FairnessAuditQueryService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.ListAsync(cancellationToken)));

        group.MapGet("/{id:guid}", async (Guid id, FairnessAuditQueryService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.GetAsync(id, cancellationToken)));

        return app;
    }
}
