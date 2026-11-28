using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Domain.Applications;

public interface IPipelineReader
{
    Task<IReadOnlyList<PipelineItem>> ListByPostingAsync(Guid jobPostingId, PipelineStage? stage, CancellationToken cancellationToken);

    Task<PipelineDetail?> GetDetailAsync(Guid applicationId, CancellationToken cancellationToken);

    /// <summary>The assessment of the newest <c>Recruitment</c> run that assessed the application, the same one the list shows as its latest assessment.</summary>
    Task<Assessment?> GetLatestAssessmentAsync(Guid applicationId, CancellationToken cancellationToken);

    /// <summary>Whether <see cref="GetLatestAssessmentAsync"/> finds an assessment, without loading it.</summary>
    Task<bool> HasAssessmentAsync(Guid applicationId, CancellationToken cancellationToken);

    Task<CvFile?> GetCvAsync(Guid applicationId, CancellationToken cancellationToken);
}
