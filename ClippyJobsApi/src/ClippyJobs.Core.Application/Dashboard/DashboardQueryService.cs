using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Dashboard;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Application.Dashboard;

/// <summary>The recruiter dashboard (arc42 5.2.11): counts and short lists, no CV content and no personal data.</summary>
public class DashboardQueryService(IDashboardReader reader, DailyBudgetService dailyBudget, IAgentClient agent, IClock clock)
{
    public const int AttentionListSize = 10;
    public const int RecentRunCount = 5;
    public static readonly TimeSpan StoppedRunWindow = TimeSpan.FromDays(7);

    public async Task<DashboardDto> GetAsync(CancellationToken cancellationToken)
    {
        // The agent call does not touch the database, so it runs alongside the queries and only its own short time-out adds up.
        var agentStatus = agent.GetStatusAsync(cancellationToken);

        var postings = await reader.ListPostingsAsync(cancellationToken);
        var recentRuns = await reader.ListRecentRunsAsync(RecentRunCount, cancellationToken);
        var stoppedRuns = await reader.ListStoppedRunsAsync(clock.UtcNow - StoppedRunWindow, AttentionListSize, cancellationToken);
        var proposals = await reader.ListPendingProposalsAsync(AttentionListSize, cancellationToken);
        var audit = await reader.GetLatestAuditAsync(cancellationToken);
        var budget = await dailyBudget.GetTodayAsync(cancellationToken);

        var titles = postings.ToDictionary(posting => posting.JobPostingId, posting => posting.Title);
        string TitleOf(Guid postingId) => titles.GetValueOrDefault(postingId, string.Empty);
        var visible = postings.Where(posting => posting.Status != JobStatus.Draft).OrderByDescending(posting => posting.CreatedAt).ToList();

        var attention = new AttentionDto(
            [.. visible.Where(posting => posting.AwaitingScreening > 0).Select(posting => new AwaitingScreeningDto(posting.JobPostingId, posting.Title, posting.AwaitingScreening))],
            [.. proposals.Select(proposal => new PendingProposalDto(proposal.ProposalId, proposal.RunId, proposal.JobPostingId, TitleOf(proposal.JobPostingId), proposal.ProposedCount, proposal.RunFinishedAt))],
            [.. stoppedRuns.Select(run => new StoppedRunDto(run.RunId, run.JobPostingId, TitleOf(run.JobPostingId), run.Status, run.FinishedAt))]);

        var pipeline = visible.Select(posting => new PostingPipelineDto(
            posting.JobPostingId,
            posting.Title,
            posting.Status,
            [.. Enum.GetValues<PipelineStage>().Select(stage => new StageCountDto(stage, posting.StageCounts.GetValueOrDefault(stage)))]));

        return new DashboardDto(
            attention,
            [.. pipeline],
            new PostingCountsDto(Count(postings, JobStatus.Draft), Count(postings, JobStatus.Published), Count(postings, JobStatus.Closed)),
            [.. recentRuns.Select(run => new RecentRunDto(run.RunId, run.JobPostingId, TitleOf(run.JobPostingId), run.Status, run.AssessedCount, run.TotalCount, run.CostUsd, run.CreatedAt))],
            new BudgetDto(budget.CommittedUsd, budget.DailyLimitUsd, budget.RunBudgetUsd),
            audit is null ? null : new LatestAuditDto(audit.AuditId, audit.JobPostingId, TitleOf(audit.JobPostingId), audit.Status, audit.CreatedAt, audit.FinishedAt, audit.HasAlarm),
            new AgentStatusDto(await agentStatus));
    }

    private static int Count(IReadOnlyList<PostingOverview> postings, JobStatus status) => postings.Count(posting => posting.Status == status);
}
