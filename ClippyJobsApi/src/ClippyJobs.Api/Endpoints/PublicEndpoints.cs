using ClippyJobs.Core.Application.Applications;
using ClippyJobs.Core.Domain.Applications;

namespace ClippyJobs.Api.Endpoints;

public static class PublicEndpoints
{
    public const string SubmissionsRateLimitPolicy = "PublicSubmissions";

    public static IEndpointRouteBuilder MapPublicEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapPublicGroup();

        group.MapGet("/job-postings", async (PublicJobBoardQueryService board, CancellationToken cancellationToken) =>
            TypedResults.Ok(await board.ListPostingsAsync(cancellationToken)));

        group.MapGet("/job-postings/{id:guid}", async (Guid id, PublicJobBoardQueryService board, CancellationToken cancellationToken) =>
            TypedResults.Ok(await board.GetPostingAsync(id, cancellationToken)));

        group.MapGet("/cvs", async (Guid? jobPostingId, PublicJobBoardQueryService board, CancellationToken cancellationToken) =>
            jobPostingId is { } postingId
                ? Results.Ok(await board.ListCvsForPostingAsync(postingId, cancellationToken))
                : Results.Ok(await board.ListCvsAsync(cancellationToken)));

        group.MapPost("/job-postings/{id:guid}/applications", async (Guid id, ApplyRequest request, ApplicationSubmissionService submission, CancellationToken cancellationToken) =>
            Results.Json(await submission.ApplyAsync(id, request.CvName, ApplicationPurpose.Recruitment, cancellationToken), statusCode: StatusCodes.Status201Created))
            .RequireRateLimiting(SubmissionsRateLimitPolicy);

        return app;
    }

    public sealed record ApplyRequest(string? CvName);
}
