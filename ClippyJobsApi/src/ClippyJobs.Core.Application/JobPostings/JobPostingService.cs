using ClippyJobs.Common.Abstractions;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Jobs;

namespace ClippyJobs.Core.Application.JobPostings;

public class JobPostingService(IJobPostingRepository repository, IUnitOfWork unitOfWork, IClock clock)
{
    public async Task<JobPostingDto> CreateAsync(CreateJobPostingRequest request, CancellationToken cancellationToken)
    {
        var posting = JobPosting.Create(request.Title ?? string.Empty, request.Description ?? string.Empty, clock);
        await repository.AddAsync(posting, cancellationToken);
        return await SaveAsync(posting, cancellationToken);
    }

    public async Task<JobPostingDto> UpdateAsync(Guid id, UpdateJobPostingRequest request, CancellationToken cancellationToken) =>
        await ChangeAsync(id, posting => posting.Edit(request.Title ?? string.Empty, request.Description ?? string.Empty), cancellationToken);

    public async Task<JobPostingDto> AddRequirementAsync(Guid id, AddRequirementRequest request, CancellationToken cancellationToken) =>
        await ChangeAsync(
            id,
            posting =>
            {
                var kind = request.Kind ?? throw new ValidationFailedException(new Dictionary<string, string[]> { ["kind"] = ["required"] });
                posting.AddRequirement(request.Description ?? string.Empty, kind, request.Weight);
            },
            cancellationToken);

    public async Task<JobPostingDto> RemoveRequirementAsync(Guid id, Guid requirementId, CancellationToken cancellationToken) =>
        await ChangeAsync(id, posting => posting.RemoveRequirement(requirementId), cancellationToken);

    public async Task<JobPostingDto> PublishAsync(Guid id, CancellationToken cancellationToken) =>
        await ChangeAsync(id, posting => posting.Publish(clock), cancellationToken);

    public async Task<JobPostingDto> CloseAsync(Guid id, CancellationToken cancellationToken) =>
        await ChangeAsync(id, posting => posting.Close(clock), cancellationToken);

    public async Task<JobPostingDto> GetAsync(Guid id, CancellationToken cancellationToken) =>
        JobPostingDto.From(await LoadAsync(id, cancellationToken));

    public async Task<IReadOnlyList<JobPostingSummaryDto>> ListAsync(JobStatus? status, CancellationToken cancellationToken) =>
        [.. (await repository.ListAsync(status, includeRequirements: true, cancellationToken)).Select(JobPostingSummaryDto.From)];

    private async Task<JobPosting> LoadAsync(Guid id, CancellationToken cancellationToken) =>
        await repository.GetByIdAsync(id, cancellationToken) ?? throw new NotFoundException(JobPostingErrorCodes.NotFound);

    private async Task<JobPostingDto> ChangeAsync(Guid id, Action<JobPosting> change, CancellationToken cancellationToken)
    {
        var posting = await LoadAsync(id, cancellationToken);
        change(posting);
        return await SaveAsync(posting, cancellationToken);
    }

    private async Task<JobPostingDto> SaveAsync(JobPosting posting, CancellationToken cancellationToken)
    {
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return JobPostingDto.From(posting);
    }
}
