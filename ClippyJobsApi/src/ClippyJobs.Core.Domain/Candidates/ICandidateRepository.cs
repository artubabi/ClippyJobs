using ClippyJobs.Core.Domain.Abstractions;

namespace ClippyJobs.Core.Domain.Candidates;

public interface ICandidateRepository : IRepository<Candidate>
{
    Task<Candidate?> GetByCvNameAsync(CvName cvName, CancellationToken cancellationToken);

    Task<bool> CvNameExistsAsync(CvName cvName, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> ListCvNamesAsync(CancellationToken cancellationToken);
}
