using ClippyJobs.Core.Application.Pipeline;
using ClippyJobs.Core.Domain.Applications;

namespace ClippyJobs.Api.Endpoints;

public static class PipelineEndpoints
{
    public static IEndpointRouteBuilder MapPipeline(this IEndpointRouteBuilder app)
    {
        var group = app.MapRecruiterGroup();

        group.MapGet("/job-postings/{id:guid}/applications", async (Guid id, PipelineStage? stage, PipelineService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.ListByPostingAsync(id, stage, cancellationToken)));

        group.MapGet("/applications/{id:guid}", async (Guid id, PipelineService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.GetDetailAsync(id, cancellationToken)));

        group.MapGet("/applications/{id:guid}/cv", async (Guid id, HttpContext context, PipelineService service, CancellationToken cancellationToken) =>
        {
            var cv = await service.GetCvAsync(id, cancellationToken);
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers.ContentDisposition = $"inline; filename=\"{cv.CvName}.pdf\"";
            return TypedResults.File(cv.Pdf, "application/pdf");
        });

        group.MapPost("/applications/{id:guid}/shortlist", async (Guid id, PipelineService service, CancellationToken cancellationToken) =>
        {
            await service.ShortlistAsync(id, cancellationToken);
            return TypedResults.NoContent();
        });

        group.MapPost("/applications/{id:guid}/move", async (Guid id, MoveRequest request, PipelineService service, CancellationToken cancellationToken) =>
        {
            await service.MoveAsync(id, request.Stage, cancellationToken);
            return TypedResults.NoContent();
        });

        group.MapPost("/applications/{id:guid}/reject", async (Guid id, RejectRequest request, PipelineService service, CancellationToken cancellationToken) =>
        {
            await service.RejectAsync(id, request.Reason, cancellationToken);
            return TypedResults.NoContent();
        });

        group.MapPost("/applications/{id:guid}/unshortlist", async (Guid id, UnshortlistRequest? request, PipelineService service, CancellationToken cancellationToken) =>
        {
            await service.UnshortlistAsync(id, request?.Reason, cancellationToken);
            return TypedResults.NoContent();
        });

        return app;
    }
}
