using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.Core.Infrastructure.Persistence;

public class ApplicationRepository(ClippyJobsDbContext context) : EfRepository<JobApplication>(context), IApplicationRepository
{
    public Task<bool> ExistsActiveAsync(Guid candidateId, Guid jobPostingId, CancellationToken cancellationToken) =>
        Set.AnyAsync(application => application.CandidateId == candidateId && application.JobPostingId == jobPostingId && application.Stage != PipelineStage.Rejected, cancellationToken);

    public Task<bool> ExistsAnyAsync(Guid candidateId, Guid jobPostingId, CancellationToken cancellationToken) =>
        Set.AnyAsync(application => application.CandidateId == candidateId && application.JobPostingId == jobPostingId, cancellationToken);

    public async Task<IReadOnlyList<string>> ListActiveCvNamesAsync(Guid jobPostingId, CancellationToken cancellationToken)
    {
        var names = await (from application in Set
                           join candidate in Context.Set<Candidate>() on application.CandidateId equals candidate.Id
                           where application.JobPostingId == jobPostingId && application.Stage != PipelineStage.Rejected
                           select candidate.CvName).Distinct().ToListAsync(cancellationToken);
        return [.. names.Select(name => name.Value)];
    }

    public Task<int> CountForPostingAsync(Guid jobPostingId, CancellationToken cancellationToken) =>
        Set.CountAsync(application => application.JobPostingId == jobPostingId, cancellationToken);

    public Task<int> CountAsync(Guid jobPostingId, ApplicationPurpose purpose, PipelineStage stage, CancellationToken cancellationToken) =>
        Eligible(jobPostingId, purpose, stage).CountAsync(cancellationToken);

    public async Task<IReadOnlyList<JobApplication>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await Set.Where(application => ids.Contains(application.Id)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<JobApplication>> ListOldestAsync(Guid jobPostingId, ApplicationPurpose purpose, PipelineStage stage, int count, CancellationToken cancellationToken) =>
        await Eligible(jobPostingId, purpose, stage)
            .OrderBy(application => application.SubmittedAt)
            .ThenBy(application => application.Id)
            .Take(count)
            .ToListAsync(cancellationToken);

    // Applications stay in their stage until the agent submits an assessment, so members of a run that is still going are excluded.
    private IQueryable<JobApplication> Eligible(Guid jobPostingId, ApplicationPurpose purpose, PipelineStage stage) =>
        Set.Where(application => application.JobPostingId == jobPostingId && application.Purpose == purpose && application.Stage == stage
            && !(from member in Context.Set<ScreeningRunApplication>()
                 join run in Context.Set<ScreeningRun>() on member.ScreeningRunId equals run.Id
                 where member.ApplicationId == application.Id && (run.Status == ScreeningRunStatus.Pending || run.Status == ScreeningRunStatus.Running)
                 select member).Any());
}
