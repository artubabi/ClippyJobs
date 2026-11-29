using ClippyJobs.Core.Application.Screening;

namespace ClippyJobs.Api.Endpoints;

public static class ScreeningEndpoints
{
    public static IEndpointRouteBuilder MapScreening(this IEndpointRouteBuilder app)
    {
        var group = app.MapRecruiterGroup();

        group.MapPost("/job-postings/{id:guid}/screening-runs", async (Guid id, StartScreeningRequest request, ScreeningRunService service, CancellationToken cancellationToken) =>
        {
            var runId = await service.StartAsync(id, request.Count, cancellationToken);
            return TypedResults.Accepted($"/screening-runs/{runId}", new ScreeningRunStartedDto(runId));
        });

        group.MapGet("/job-postings/{id:guid}/screening-runs", async (Guid id, ScreeningRunQueryService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.ListByPostingAsync(id, cancellationToken)));

        group.MapGet("/job-postings/{id:guid}/screening-eligible-count", async (Guid id, ScreeningRunQueryService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.GetEligibleCountAsync(id, cancellationToken)));

        group.MapGet("/screening-runs", async (int? limit, ScreeningRunQueryService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.ListRecentAsync(limit, cancellationToken)));

        group.MapGet("/screening-runs/{runId:guid}", async (Guid runId, ScreeningRunQueryService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.GetAsync(runId, cancellationToken)));

        group.MapGet("/agent-status", async (AgentStatusService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.GetAsync(cancellationToken)));

        return app;
    }
}
