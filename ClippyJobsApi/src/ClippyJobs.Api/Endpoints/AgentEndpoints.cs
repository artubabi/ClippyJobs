using ClippyJobs.Core.Application.Screening;

namespace ClippyJobs.Api.Endpoints;

public static class AgentEndpoints
{
    public const string RateLimitPolicy = "AgentTools";
    public const string RunIdRouteValue = "runId";

    public static IEndpointRouteBuilder MapAgentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapAgentGroup().MapGroup($"/runs/{{{RunIdRouteValue}:guid}}").RequireRateLimiting(RateLimitPolicy);

        group.MapGet("/job", async (Guid runId, AgentToolService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.GetJobAsync(runId, cancellationToken)));

        group.MapGet("/applications", async (Guid runId, AgentToolService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.ListApplicationsAsync(runId, cancellationToken)));

        group.MapGet("/applications/{applicationId:guid}/cv", async (Guid runId, Guid applicationId, HttpContext context, AgentToolService service, CancellationToken cancellationToken) =>
        {
            var cv = await service.GetCvAsync(runId, applicationId, cancellationToken);
            context.Response.Headers.CacheControl = "no-store";
            return TypedResults.Ok(cv);
        });

        group.MapPost("/assessments", async (Guid runId, AssessmentSubmission request, AgentToolService service, CancellationToken cancellationToken) =>
            Results.Json(await service.SubmitAssessmentAsync(runId, request, cancellationToken), statusCode: StatusCodes.Status201Created));

        group.MapPost("/shortlist-proposal", async (Guid runId, ShortlistProposalSubmission request, AgentToolService service, CancellationToken cancellationToken) =>
            Results.Json(await service.ProposeShortlistAsync(runId, request, cancellationToken), statusCode: StatusCodes.Status201Created));

        group.MapPost("/completion", async (Guid runId, CompletionRequest request, AgentToolService service, CancellationToken cancellationToken) =>
        {
            await service.CompleteAsync(runId, request, cancellationToken);
            return TypedResults.NoContent();
        });

        return app;
    }
}
