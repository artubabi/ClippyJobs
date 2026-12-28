using ClippyJobs.Core.Application.Fairness;

namespace ClippyJobs.Api.Endpoints;

public static class FairnessEndpoints
{
    public static IEndpointRouteBuilder MapFairness(this IEndpointRouteBuilder app)
    {
        var group = app.MapAuditorGroup("/fairness-audits");

        group.MapGet("/", async (FairnessAuditQueryService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.ListAsync(cancellationToken)));

        group.MapGet("/{id:guid}", async (Guid id, FairnessAuditQueryService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.GetAsync(id, cancellationToken)));

        group.MapGet("/postings", async (FairnessAuditQueryService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.ListPostingsAsync(cancellationToken)));

        group.MapGet("/settings", (FairnessAuditService service) => TypedResults.Ok(service.GetSettings()));

        group.MapPost("/estimate", (FairnessAuditRequest request, FairnessAuditService service) => TypedResults.Ok(service.Estimate(request)));

        group.MapPost("/{id:guid}/cancel", async (Guid id, FairnessAuditService service, CancellationToken cancellationToken) =>
        {
            await service.CancelAsync(id, cancellationToken);
            return TypedResults.NoContent();
        });

        app.MapAuditorGroup().MapPost("/job-postings/{id:guid}/fairness-audits", async (Guid id, FairnessAuditRequest request, FairnessAuditService service, CancellationToken cancellationToken) =>
        {
            var auditId = await service.StartAsync(id, request, cancellationToken);
            return TypedResults.Accepted($"/fairness-audits/{auditId}", new FairnessAuditStartedDto(auditId));
        });

        return app;
    }
}
