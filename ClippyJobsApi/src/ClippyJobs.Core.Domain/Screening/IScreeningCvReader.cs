using ClippyJobs.Core.Domain.Candidates;

namespace ClippyJobs.Core.Domain.Screening;

public sealed record ScreeningCv(string SanitizedText, CvFlags Flags);

public interface IScreeningCvReader
{
    Task<ScreeningCv?> GetCvAsync(Guid applicationId, CancellationToken cancellationToken);
}
