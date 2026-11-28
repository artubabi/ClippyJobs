using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Dashboard;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.Core.Infrastructure.Persistence;

public class DashboardReader(ClippyJobsDbContext context) : IDashboardReader
{
    private IQueryable<JobApplication> RecruitmentApplications =>
        context.Set<JobApplication>().AsNoTracking().Where(application => application.Purpose == ApplicationPurpose.Recruitment);

    private IQueryable<ScreeningRun> RecruitmentRuns =>
        context.Set<ScreeningRun>().AsNoTracking().Where(run => run.Purpose == ApplicationPurpose.Recruitment);

    public async Task<IReadOnlyList<PostingOverview>> ListPostingsAsync(CancellationToken cancellationToken)
    {
        var postings = await context.Set<JobPosting>().AsNoTracking()
            .Select(posting => new { posting.Id, posting.Title, posting.Status, posting.CreatedAt })
            .ToListAsync(cancellationToken);

        var stageCounts = await RecruitmentApplications
            .GroupBy(application => new { application.JobPostingId, application.Stage })
            .Select(group => new { group.Key.JobPostingId, group.Key.Stage, Count = group.Count() })
            .ToListAsync(cancellationToken);

        var awaiting = await RecruitmentApplications
            .Where(application => application.Stage == PipelineStage.New)
            .NotInUnfinishedRun(context)
            .GroupBy(application => application.JobPostingId)
            .Select(group => new { JobPostingId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.JobPostingId, row => row.Count, cancellationToken);

        var stagesByPosting = stageCounts.ToLookup(row => row.JobPostingId);

        return
        [
            .. postings.Select(posting => new PostingOverview(
                posting.Id,
                posting.Title,
                posting.Status,
                posting.CreatedAt,
                stagesByPosting[posting.Id].ToDictionary(row => row.Stage, row => row.Count),
                awaiting.GetValueOrDefault(posting.Id))),
        ];
    }

    public Task<IReadOnlyList<RunOverview>> ListRecentRunsAsync(int count, CancellationToken cancellationToken) =>
        OverviewsAsync(RecruitmentRuns.OrderByDescending(run => run.CreatedAt).ThenByDescending(run => run.Id).Take(count), cancellationToken);

    public Task<IReadOnlyList<RunOverview>> ListStoppedRunsAsync(DateTimeOffset finishedSince, int count, CancellationToken cancellationToken) =>
        OverviewsAsync(
            RecruitmentRuns
                .Where(run => (run.Status == ScreeningRunStatus.Failed || run.Status == ScreeningRunStatus.TimedOut || run.Status == ScreeningRunStatus.LimitExceeded)
                    && run.FinishedAt >= finishedSince)
                .OrderByDescending(run => run.FinishedAt)
                .ThenByDescending(run => run.Id)
                .Take(count),
            cancellationToken);

    public async Task<IReadOnlyList<PendingProposalOverview>> ListPendingProposalsAsync(int count, CancellationToken cancellationToken)
    {
        var rows = await RecruitmentRuns
            .Where(run => run.Status != ScreeningRunStatus.Pending && run.Status != ScreeningRunStatus.Running
                && run.Proposal != null && run.Proposal.Status == ShortlistProposalStatus.PendingReview)
            .OrderByDescending(run => run.FinishedAt)
            .ThenByDescending(run => run.Id)
            .Take(count)
            .Select(run => new { ProposalId = run.Proposal!.Id, RunId = run.Id, run.JobPostingId, Proposed = run.Proposal.Items.Count, run.FinishedAt })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(row => new PendingProposalOverview(row.ProposalId, row.RunId, row.JobPostingId, row.Proposed, row.FinishedAt))];
    }

    public async Task<AuditOverview?> GetLatestAuditAsync(CancellationToken cancellationToken)
    {
        var audit = await context.Set<FairnessAuditRun>().AsNoTracking()
            .Include("_results")
            .OrderByDescending(run => run.CreatedAt)
            .ThenByDescending(run => run.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return audit is null ? null : new AuditOverview(audit.Id, audit.JobPostingId, audit.Status, audit.CreatedAt, audit.FinishedAt, audit.HasAlarm);
    }

    private async Task<IReadOnlyList<RunOverview>> OverviewsAsync(IQueryable<ScreeningRun> runs, CancellationToken cancellationToken)
    {
        var rows = await runs
            .Select(run => new
            {
                run.Id,
                run.JobPostingId,
                run.Status,
                Assessed = run.Assessments.Count,
                Total = context.Set<ScreeningRunApplication>().Count(member => member.ScreeningRunId == run.Id),
                run.CostUsd,
                run.CreatedAt,
                run.FinishedAt,
            })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(row => new RunOverview(row.Id, row.JobPostingId, row.Status, row.Assessed, row.Total, row.CostUsd, row.CreatedAt, row.FinishedAt))];
    }
}
