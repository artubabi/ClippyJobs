namespace ClippyJobs.Core.Domain.Applications;

public interface IPipelineReader
{
    Task<IReadOnlyList<PipelineItem>> ListByPostingAsync(Guid jobPostingId, PipelineStage? stage, CancellationToken cancellationToken);

    Task<PipelineDetail?> GetDetailAsync(Guid applicationId, CancellationToken cancellationToken);

    Task<CvFile?> GetCvAsync(Guid applicationId, CancellationToken cancellationToken);
}
