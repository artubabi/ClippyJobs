using ClippyJobs.Core.Application.JobPostings;
using ClippyJobs.Core.Domain.Jobs;

namespace ClippyJobs.Api.Endpoints;

public static class JobPostingEndpoints
{
    public static IEndpointRouteBuilder MapJobPostings(this IEndpointRouteBuilder app)
    {
        var group = app.MapRecruiterGroup("/job-postings");

        group.MapGet("/", async (JobStatus? status, JobPostingService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.ListAsync(status, cancellationToken)));

        group.MapGet("/{id:guid}", async (Guid id, JobPostingService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.GetAsync(id, cancellationToken)));

        group.MapPost("/", async (CreateJobPostingRequest request, JobPostingService service, CancellationToken cancellationToken) =>
        {
            var posting = await service.CreateAsync(request, cancellationToken);
            return TypedResults.Created($"/job-postings/{posting.Id}", posting);
        });

        group.MapPut("/{id:guid}", async (Guid id, UpdateJobPostingRequest request, JobPostingService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.UpdateAsync(id, request, cancellationToken)));

        group.MapPost("/{id:guid}/requirements", async (Guid id, AddRequirementRequest request, JobPostingService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.AddRequirementAsync(id, request, cancellationToken)));

        group.MapDelete("/{id:guid}/requirements/{requirementId:guid}", async (Guid id, Guid requirementId, JobPostingService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.RemoveRequirementAsync(id, requirementId, cancellationToken)));

        group.MapPost("/{id:guid}/publish", async (Guid id, JobPostingService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.PublishAsync(id, cancellationToken)));

        group.MapPost("/{id:guid}/close", async (Guid id, JobPostingService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.CloseAsync(id, cancellationToken)));

        return app;
    }
}
