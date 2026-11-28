using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Jobs;

namespace ClippyJobs.Core.Application.Applications;

public class PublicJobBoardQueryService(IJobPostingRepository postings, ICandidateRepository candidates, IApplicationRepository applications)
{
    public async Task<IReadOnlyList<PublicJobPostingSummaryDto>> ListPostingsAsync(CancellationToken cancellationToken) =>
        [.. (await postings.ListAsync(JobStatus.Published, includeRequirements: false, cancellationToken)).Select(posting => new PublicJobPostingSummaryDto(posting.Id, posting.Title, posting.Description))];

    public async Task<PublicJobPostingDto> GetPostingAsync(Guid id, CancellationToken cancellationToken)
    {
        var posting = await GetPublishedAsync(id, cancellationToken);

        return new PublicJobPostingDto(
            posting.Id,
            posting.Title,
            posting.Description,
            [.. posting.Requirements.Select(requirement => new PublicRequirementDto(requirement.Description, requirement.Kind))]);
    }

    public async Task<IReadOnlyList<PublicCvDto>> ListCvsAsync(CancellationToken cancellationToken) =>
        [.. (await candidates.ListCvNamesAsync(cancellationToken)).Select(name => new PublicCvDto(name))];

    public async Task<IReadOnlyList<PublicCvAvailabilityDto>> ListCvsForPostingAsync(Guid postingId, CancellationToken cancellationToken)
    {
        var posting = await GetPublishedAsync(postingId, cancellationToken);
        var used = (await applications.ListActiveCvNamesAsync(posting.Id, cancellationToken)).ToHashSet(StringComparer.Ordinal);
        return [.. (await candidates.ListCvNamesAsync(cancellationToken)).Select(name => new PublicCvAvailabilityDto(name, used.Contains(name)))];
    }

    private async Task<JobPosting> GetPublishedAsync(Guid id, CancellationToken cancellationToken)
    {
        var posting = await postings.GetByIdAsync(id, cancellationToken);
        return posting is { Status: JobStatus.Published } ? posting : throw new NotFoundException(JobPostingErrorCodes.NotFound);
    }
}
