using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Application.Dashboard;
using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Dashboard;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Core.Application.Tests.Dashboard;

public class DashboardQueryServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }

    private sealed class FakeReader : IDashboardReader
    {
        public List<PostingOverview> Postings { get; } = [];

        public List<RunOverview> RecentRuns { get; } = [];

        public List<RunOverview> StoppedRuns { get; } = [];

        public List<PendingProposalOverview> Proposals { get; } = [];

        public AuditOverview? Audit { get; set; }

        public int? RecentCount { get; private set; }

        public (DateTimeOffset Since, int Count)? StoppedQuery { get; private set; }

        public int? ProposalCount { get; private set; }

        public Task<IReadOnlyList<PostingOverview>> ListPostingsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<PostingOverview>>(Postings);

        public Task<IReadOnlyList<RunOverview>> ListRecentRunsAsync(int count, CancellationToken cancellationToken)
        {
            RecentCount = count;
            return Task.FromResult<IReadOnlyList<RunOverview>>(RecentRuns);
        }

        public Task<IReadOnlyList<RunOverview>> ListStoppedRunsAsync(DateTimeOffset finishedSince, int count, CancellationToken cancellationToken)
        {
            StoppedQuery = (finishedSince, count);
            return Task.FromResult<IReadOnlyList<RunOverview>>(StoppedRuns);
        }

        public Task<IReadOnlyList<PendingProposalOverview>> ListPendingProposalsAsync(int count, CancellationToken cancellationToken)
        {
            ProposalCount = count;
            return Task.FromResult<IReadOnlyList<PendingProposalOverview>>(Proposals);
        }

        public Task<AuditOverview?> GetLatestAuditAsync(CancellationToken cancellationToken) => Task.FromResult(Audit);
    }

    private sealed class FakeRuns : IScreeningRunRepository
    {
        public List<RunBudgetUsage> Usages { get; } = [];

        public Task<IReadOnlyList<RunBudgetUsage>> ListBudgetUsageSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RunBudgetUsage>>(Usages);

        public Task<ScreeningRun?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task AddAsync(ScreeningRun aggregate, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Remove(ScreeningRun aggregate) => throw new NotSupportedException();

        public Task<ScreeningRun?> GetByProposalIdAsync(Guid proposalId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<ScreeningRun>> ListUnfinishedCreatedBeforeAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeAgent : IAgentClient
    {
        public AgentStatus Status { get; set; } = AgentStatus.Ready;

        public Task StartRunAsync(Guid runId, ScreeningMode mode, string canaryToken, AgentRunLimits limits, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<AgentStatus> GetStatusAsync(CancellationToken cancellationToken) => Task.FromResult(Status);
    }

    private readonly FakeReader _reader = new();
    private readonly FakeRuns _runs = new();
    private readonly FakeAgent _agent = new();
    private readonly DashboardQueryService _service;

    public DashboardQueryServiceTests()
    {
        var options = Options.Create(new ScreeningOptions { DailyBudgetUsd = 10m, MaxBudgetUsd = 1m });
        _service = new DashboardQueryService(_reader, new DailyBudgetService(_runs, new FakeClock(), options), new AgentStatusService(_agent), new FakeClock());
    }

    private static PostingOverview Posting(string title, JobStatus status, int minutesAgo, int awaiting = 0, IReadOnlyDictionary<PipelineStage, int>? stages = null) =>
        new(Guid.NewGuid(), title, status, Now.AddMinutes(-minutesAgo), stages ?? new Dictionary<PipelineStage, int>(), awaiting);

    private static RunOverview Run(Guid postingId, ScreeningRunStatus status) =>
        new(Guid.NewGuid(), postingId, status, 2, 3, 0.4m, Now.AddHours(-1), Now.AddMinutes(-30));

    [Fact]
    public async Task Without_any_data_every_block_is_empty_and_the_budget_untouched()
    {
        var dashboard = await _service.GetAsync(CancellationToken.None);

        Assert.Empty(dashboard.Attention.AwaitingScreening);
        Assert.Empty(dashboard.Attention.PendingProposals);
        Assert.Empty(dashboard.Attention.StoppedRuns);
        Assert.Empty(dashboard.Pipeline);
        Assert.Equal(new PostingCountsDto(0, 0, 0), dashboard.Postings);
        Assert.Empty(dashboard.RecentRuns);
        Assert.Equal(new BudgetDto(0m, 10m, 1m), dashboard.Budget);
        Assert.Null(dashboard.Fairness);
        Assert.Equal(AgentStatus.Ready, dashboard.Agent.Status);
    }

    [Fact]
    public async Task Counts_the_postings_by_status()
    {
        _reader.Postings.AddRange(
        [
            Posting("Draft", JobStatus.Draft, 1),
            Posting("Open one", JobStatus.Published, 2),
            Posting("Open two", JobStatus.Published, 3),
            Posting("Closed", JobStatus.Closed, 4),
        ]);

        var dashboard = await _service.GetAsync(CancellationToken.None);

        Assert.Equal(new PostingCountsDto(1, 2, 1), dashboard.Postings);
    }

    [Fact]
    public async Task Shows_the_pipeline_of_every_posting_that_is_not_a_draft_with_all_stages_in_order()
    {
        var older = Posting("Older", JobStatus.Closed, 60, stages: new Dictionary<PipelineStage, int> { [PipelineStage.Rejected] = 1 });
        var newer = Posting("Newer", JobStatus.Published, 5, stages: new Dictionary<PipelineStage, int> { [PipelineStage.New] = 3, [PipelineStage.Shortlisted] = 2 });
        _reader.Postings.AddRange([older, Posting("Draft", JobStatus.Draft, 1), newer]);

        var dashboard = await _service.GetAsync(CancellationToken.None);

        Assert.Equal([newer.JobPostingId, older.JobPostingId], dashboard.Pipeline.Select(posting => posting.JobPostingId));
        var stages = dashboard.Pipeline[0].Stages;
        Assert.Equal(Enum.GetValues<PipelineStage>(), stages.Select(stage => stage.Stage));
        Assert.Equal([3, 0, 2, 0, 0, 0], stages.Select(stage => stage.Count));
        Assert.Equal("Newer", dashboard.Pipeline[0].Title);
        Assert.Equal(JobStatus.Published, dashboard.Pipeline[0].Status);
    }

    [Fact]
    public async Task Lists_the_postings_with_applications_waiting_for_screening_newest_posting_first()
    {
        var older = Posting("Older", JobStatus.Published, 60, awaiting: 2);
        var newer = Posting("Newer", JobStatus.Closed, 5, awaiting: 1);
        _reader.Postings.AddRange([older, Posting("Nothing waiting", JobStatus.Published, 1), newer]);

        var dashboard = await _service.GetAsync(CancellationToken.None);

        Assert.Equal(
            [new AwaitingScreeningDto(newer.JobPostingId, "Newer", 1), new AwaitingScreeningDto(older.JobPostingId, "Older", 2)],
            dashboard.Attention.AwaitingScreening);
    }

    [Fact]
    public async Task Lists_pending_proposals_and_runs_stopped_in_the_last_seven_days_with_their_posting_title()
    {
        var posting = Posting("Backend", JobStatus.Published, 10);
        _reader.Postings.Add(posting);
        var proposal = new PendingProposalOverview(Guid.NewGuid(), Guid.NewGuid(), posting.JobPostingId, 3, Now.AddMinutes(-2));
        _reader.Proposals.Add(proposal);
        var stopped = Run(posting.JobPostingId, ScreeningRunStatus.TimedOut);
        _reader.StoppedRuns.Add(stopped);

        var dashboard = await _service.GetAsync(CancellationToken.None);

        Assert.Equal([new PendingProposalDto(proposal.ProposalId, proposal.RunId, posting.JobPostingId, "Backend", 3, proposal.RunFinishedAt)], dashboard.Attention.PendingProposals);
        Assert.Equal([new StoppedRunDto(stopped.RunId, posting.JobPostingId, "Backend", ScreeningRunStatus.TimedOut, stopped.FinishedAt)], dashboard.Attention.StoppedRuns);
        Assert.Equal((Now.AddDays(-7), DashboardQueryService.AttentionListSize), _reader.StoppedQuery);
        Assert.Equal(DashboardQueryService.AttentionListSize, _reader.ProposalCount);
    }

    [Fact]
    public async Task Lists_the_last_five_runs()
    {
        var posting = Posting("Backend", JobStatus.Published, 10);
        _reader.Postings.Add(posting);
        var run = Run(posting.JobPostingId, ScreeningRunStatus.Completed);
        _reader.RecentRuns.Add(run);

        var dashboard = await _service.GetAsync(CancellationToken.None);

        Assert.Equal([new RecentRunDto(run.RunId, posting.JobPostingId, "Backend", ScreeningRunStatus.Completed, 2, 3, 0.4m, run.CreatedAt)], dashboard.RecentRuns);
        Assert.Equal(5, _reader.RecentCount);
    }

    [Fact]
    public async Task The_budget_is_what_the_screening_rule_commits_today()
    {
        _runs.Usages.AddRange([new RunBudgetUsage(ScreeningRunStatus.Completed, 0.25m, 1m), new RunBudgetUsage(ScreeningRunStatus.Running, 0m, 1m)]);

        var dashboard = await _service.GetAsync(CancellationToken.None);

        Assert.Equal(new BudgetDto(1.25m, 10m, 1m), dashboard.Budget);
    }

    [Fact]
    public async Task Shows_the_latest_audit_with_its_posting_title()
    {
        var posting = Posting("Backend", JobStatus.Published, 10);
        _reader.Postings.Add(posting);
        _reader.Audit = new AuditOverview(Guid.NewGuid(), posting.JobPostingId, FairnessAuditStatus.Completed, Now.AddDays(-1), Now.AddHours(-20), true);

        var dashboard = await _service.GetAsync(CancellationToken.None);

        Assert.Equal(new LatestAuditDto(_reader.Audit.AuditId, posting.JobPostingId, "Backend", FairnessAuditStatus.Completed, _reader.Audit.CreatedAt, _reader.Audit.FinishedAt, true), dashboard.Fairness);
    }

    [Theory]
    [InlineData(AgentStatus.Ready)]
    [InlineData(AgentStatus.NotConfigured)]
    [InlineData(AgentStatus.Unreachable)]
    public async Task Relays_the_agent_status(AgentStatus status)
    {
        _agent.Status = status;

        var dashboard = await _service.GetAsync(CancellationToken.None);

        Assert.Equal(status, dashboard.Agent.Status);
    }
}
