using ClippyJobs.Core.Application.Screening;

namespace ClippyJobs.Api.Endpoints;

public static class ShortlistEndpoints
{
    public static IEndpointRouteBuilder MapShortlist(this IEndpointRouteBuilder app)
    {
        var group = app.MapRecruiterGroup("/shortlist-proposals");

        group.MapGet("/{id:guid}", async (Guid id, ShortlistReviewService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.GetAsync(id, cancellationToken)));

        group.MapPost("/{id:guid}/accept", async (Guid id, AcceptShortlistRequest request, ShortlistReviewService service, CancellationToken cancellationToken) =>
        {
            await service.AcceptAsync(id, request.ApplicationIds, cancellationToken);
            return TypedResults.NoContent();
        });

        group.MapPost("/{id:guid}/dismiss", async (Guid id, DismissShortlistRequest request, ShortlistReviewService service, CancellationToken cancellationToken) =>
        {
            await service.DismissAsync(id, request.Reason, cancellationToken);
            return TypedResults.NoContent();
        });

        return app;
    }
}
