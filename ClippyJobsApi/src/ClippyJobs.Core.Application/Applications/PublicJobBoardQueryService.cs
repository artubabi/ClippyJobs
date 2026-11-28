using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Jobs;

namespace ClippyJobs.Core.Application.Applications;

public class PublicJobBoardQueryService(IJobPostingRepository postings, ICandidateRepository candidates)
{
    public async Task<IReadOnlyList<PublicJobPostingSummaryDto>> ListPostingsAsync(CancellationToken cancellationToken) =>
        [.. (await postings.ListAsync(JobStatus.Published, includeRequirements: false, cancellationToken)).Select(posting => new PublicJobPostingSummaryDto(posting.Id, posting.Title, posting.Description))];

    public async Task<PublicJobPostingDto> GetPostingAsync(Guid id, CancellationToken cancellationToken)
    {
        var posting = await postings.GetByIdAsync(id, cancellationToken);
        if (posting is not { Status: JobStatus.Published })
        {
            throw new NotFoundException(JobPostingErrorCodes.NotFound);
        }

        return new PublicJobPostingDto(
            posting.Id,
            posting.Title,
            posting.Description,
            [.. posting.Requirements.Select(requirement => new PublicRequirementDto(requirement.Description, requirement.Kind))]);
    }

    public async Task<IReadOnlyList<PublicCvDto>> ListCvsAsync(CancellationToken cancellationToken) =>
        [.. (await candidates.ListCvNamesAsync(cancellationToken)).Select(name => new PublicCvDto(name))];
}
