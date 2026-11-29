using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Core.Application.Tests.Screening;

public class ScreeningRunServiceTests
{
    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveCount { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.FromResult(1);
        }
    }

    private sealed class FakeRuns : IScreeningRunRepository
    {
        public List<ScreeningRun> Runs { get; } = [];

        public List<RunBudgetUsage> Usages { get; } = [];

        public DateTimeOffset? UsageRequestedSince { get; private set; }

        public Task<ScreeningRun?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Runs.SingleOrDefault(run => run.Id == id));

        public Task AddAsync(ScreeningRun aggregate, CancellationToken cancellationToken)
        {
            Runs.Add(aggregate);
            return Task.CompletedTask;
        }

        public void Remove(ScreeningRun aggregate) => Runs.Remove(aggregate);

        public Task<ScreeningRun?> GetByProposalIdAsync(Guid proposalId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<RunBudgetUsage>> ListBudgetUsageSinceAsync(DateTimeOffset since, CancellationToken cancellationToken)
        {
            UsageRequestedSince = since;
            return Task.FromResult<IReadOnlyList<RunBudgetUsage>>(Usages);
        }

        public Task<IReadOnlyList<ScreeningRun>> ListUnfinishedCreatedBeforeAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ScreeningRun>>([.. Runs.Where(run => run.Status is ScreeningRunStatus.Pending or ScreeningRunStatus.Running && run.CreatedAt < createdBefore)]);
    }

    private sealed class FakePostings(JobPosting posting) : IJobPostingRepository
    {
        public Task<JobPosting?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(id == posting.Id ? posting : null);

        public Task AddAsync(JobPosting aggregate, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Remove(JobPosting aggregate) => throw new NotSupportedException();

        public Task<IReadOnlyList<JobPosting>> ListAsync(JobStatus? status, bool includeRequirements, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeApplications(FakeRuns runs) : IApplicationRepository
    {
        public List<JobApplication> Applications { get; } = [];

        public Task<JobApplication?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Applications.SingleOrDefault(application => application.Id == id));

        public Task AddAsync(JobApplication aggregate, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Remove(JobApplication aggregate) => throw new NotSupportedException();

        public Task<bool> ExistsActiveAsync(Guid candidateId, Guid jobPostingId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> ExistsAnyAsync(Guid candidateId, Guid jobPostingId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> ListActiveCvNamesAsync(Guid jobPostingId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<int> CountForPostingAsync(Guid jobPostingId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<int> CountAsync(Guid jobPostingId, ApplicationPurpose purpose, PipelineStage stage, CancellationToken cancellationToken) =>
            Task.FromResult(Applications.Count(application => Matches(application, jobPostingId, purpose, stage)));

        public Task<IReadOnlyList<JobApplication>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<JobApplication>> ListOldestAsync(Guid jobPostingId, ApplicationPurpose purpose, PipelineStage stage, int count, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<JobApplication>>([.. Applications.Where(application => Matches(application, jobPostingId, purpose, stage)).OrderBy(application => application.SubmittedAt).Take(count)]);

        private bool Matches(JobApplication application, Guid postingId, ApplicationPurpose purpose, PipelineStage stage) =>
            application.JobPostingId == postingId && application.Purpose == purpose && application.Stage == stage
            && !runs.Runs.Any(run => run.Status is ScreeningRunStatus.Pending or ScreeningRunStatus.Running && run.ApplicationIds.Contains(application.Id));
    }

    private sealed class FakeAgent : IAgentClient
    {
        public List<(Guid RunId, ScreeningMode Mode, string Canary, AgentRunLimits Limits)> Started { get; } = [];

        public bool Unavailable { get; set; }

        public Action<Guid>? OnStart { get; set; }

        public List<CancellationToken> Tokens { get; } = [];

        public Task StartRunAsync(Guid runId, ScreeningMode mode, string canaryToken, AgentRunLimits limits, CancellationToken cancellationToken)
        {
            OnStart?.Invoke(runId);
            Tokens.Add(cancellationToken);
            if (Unavailable)
            {
                throw new AgentUnavailableException("The agent service answered with status 503.");
            }

            Started.Add((runId, mode, canaryToken, limits));
            return Task.CompletedTask;
        }

        public Task<AgentStatus> GetStatusAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private readonly FakeClock _clock = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeRuns _runs = new();
    private readonly FakeApplications _applications;
    private readonly FakeAgent _agent = new();
    private readonly ScreeningOptions _options = new() { DailyBudgetUsd = 10m, MaxApplicationsPerRun = 5, MaxTurns = 40, MaxBudgetUsd = 1m, RunTimeoutMinutes = 15 };
    private readonly JobPosting _posting;
    private readonly ScreeningRunService _service;

    public ScreeningRunServiceTests()
    {
        _applications = new FakeApplications(_runs);
        _posting = JobPosting.Create("Backend developer", "Build the API.", _clock);
        _posting.AddRequirement("C# and .NET", RequirementKind.Mandatory, 5);
        _posting.Publish(_clock);
        _service = new ScreeningRunService(_runs, _applications, new FakePostings(_posting), _agent, new DailyBudgetService(_runs, _clock, Options.Create(_options)), _unitOfWork, _clock, Options.Create(_options));
    }

    private JobApplication AddApplication(string cvName, int minutesAgo, ApplicationPurpose purpose = ApplicationPurpose.Recruitment, bool assessed = false)
    {
        var submittedAt = _clock.UtcNow;
        _clock.UtcNow = submittedAt.AddMinutes(-minutesAgo);
        var document = CvDocument.Create([1], "text", CvFlags.None);
        document.AttachSanitized("text", CvFlags.None);
        var application = JobApplication.Submit(_posting, Candidate.Register(CvName.Create(cvName), document, _clock), purpose, _clock);
        _clock.UtcNow = submittedAt;
        if (assessed)
        {
            application.MarkAssessed();
        }

        _applications.Applications.Add(application);
        return application;
    }

    public class Starting : ScreeningRunServiceTests
    {
        [Fact]
        public async Task Selects_exactly_the_oldest_new_recruitment_applications()
        {
            var newest = AddApplication("newest", 1);
            var oldest = AddApplication("oldest", 50);
            var middle = AddApplication("middle", 20);
            AddApplication("already-assessed", 100, assessed: true);
            AddApplication("audit", 90, ApplicationPurpose.FairnessAudit);

            var runId = await _service.StartAsync(_posting.Id, 2, CancellationToken.None);

            var run = Assert.Single(_runs.Runs);
            Assert.Equal(runId, run.Id);
            Assert.Equal(ScreeningMode.Shortlist, run.Mode);
            Assert.Equal(ApplicationPurpose.Recruitment, run.Purpose);
            Assert.Equal(2, run.RequestedCount);
            Assert.Equal(new[] { oldest.Id, middle.Id }.Order(), run.ApplicationIds.Order());
            Assert.DoesNotContain(newest.Id, run.ApplicationIds);
        }

        [Fact]
        public async Task Sends_the_run_to_the_agent_with_limits_and_a_random_canary_and_marks_it_running()
        {
            AddApplication("one", 10);
            AddApplication("two", 5);

            var first = await _service.StartAsync(_posting.Id, 1, CancellationToken.None);
            var second = await _service.StartAsync(_posting.Id, 1, CancellationToken.None);

            Assert.Equal(2, _agent.Started.Count);
            var sent = _agent.Started[0];
            Assert.Equal(first, sent.RunId);
            Assert.Equal(ScreeningMode.Shortlist, sent.Mode);
            Assert.Equal(new AgentRunLimits(40, 1m), sent.Limits);
            Assert.Equal(_runs.Runs[0].CanaryToken, sent.Canary);
            Assert.NotEqual(_agent.Started[0].Canary, _agent.Started[1].Canary);
            Assert.True(sent.Canary.Length >= 32);
            Assert.NotEqual(first, second);
            Assert.All(_runs.Runs, run => Assert.Equal(ScreeningRunStatus.Running, run.Status));
            Assert.Equal(40, _runs.Runs[0].MaxTurns);
            Assert.Equal(1m, _runs.Runs[0].MaxBudgetUsd);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(6)]
        public async Task Rejects_a_count_outside_the_allowed_range(int count)
        {
            AddApplication("one", 10);

            var exception = await Assert.ThrowsAsync<FriendlyException>(() => _service.StartAsync(_posting.Id, count, CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.InvalidCount, exception.Code);
            Assert.Empty(_runs.Runs);
        }

        [Fact]
        public async Task Rejects_more_applications_than_are_eligible()
        {
            AddApplication("one", 10);

            var exception = await Assert.ThrowsAsync<FriendlyException>(() => _service.StartAsync(_posting.Id, 2, CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.InvalidCount, exception.Code);
            Assert.Empty(_agent.Started);
        }

        [Fact]
        public async Task Rejects_a_posting_without_new_applications()
        {
            AddApplication("assessed", 10, assessed: true);

            var exception = await Assert.ThrowsAsync<FriendlyException>(() => _service.StartAsync(_posting.Id, 1, CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.NothingToScreen, exception.Code);
            Assert.Empty(_runs.Runs);
        }

        [Fact]
        public async Task An_unknown_posting_is_not_found()
        {
            await Assert.ThrowsAsync<NotFoundException>(() => _service.StartAsync(Guid.NewGuid(), 1, CancellationToken.None));
        }

        [Fact]
        public async Task Stops_before_the_agent_when_the_daily_budget_would_be_exceeded()
        {
            AddApplication("one", 10);
            _runs.Usages.Add(new RunBudgetUsage(ScreeningRunStatus.Completed, 9.5m, 1m));

            var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.StartAsync(_posting.Id, 1, CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.DailyBudgetExceeded, exception.Code);
            Assert.Empty(_runs.Runs);
            Assert.Empty(_agent.Started);
        }

        [Fact]
        public async Task Allows_a_run_that_fits_exactly_into_the_daily_budget()
        {
            AddApplication("one", 10);
            _runs.Usages.Add(new RunBudgetUsage(ScreeningRunStatus.Completed, 9m, 1m));

            await _service.StartAsync(_posting.Id, 1, CancellationToken.None);

            Assert.Single(_agent.Started);
        }

        [Fact]
        public async Task Reserves_the_full_budget_of_runs_that_are_still_going()
        {
            AddApplication("one", 10);
            _runs.Usages.Add(new RunBudgetUsage(ScreeningRunStatus.Running, 0m, 9.5m));

            var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.StartAsync(_posting.Id, 1, CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.DailyBudgetExceeded, exception.Code);
        }

        [Fact]
        public async Task Counts_the_budget_of_the_current_utc_day()
        {
            AddApplication("one", 10);

            await _service.StartAsync(_posting.Id, 1, CancellationToken.None);

            Assert.Equal(new DateTimeOffset(2026, 11, 27, 0, 0, 0, TimeSpan.Zero), _runs.UsageRequestedSince);
        }

        [Fact]
        public async Task Marks_the_run_running_and_saves_it_before_the_agent_is_called()
        {
            AddApplication("one", 10);
            ScreeningRunStatus? statusAtCall = null;
            var savesAtCall = 0;
            _agent.OnStart = id =>
            {
                statusAtCall = _runs.Runs.Single(run => run.Id == id).Status;
                savesAtCall = _unitOfWork.SaveCount;
            };

            await _service.StartAsync(_posting.Id, 1, CancellationToken.None);

            Assert.Equal(ScreeningRunStatus.Running, statusAtCall);
            Assert.Equal(2, savesAtCall);
        }

        [Fact]
        public async Task Finishes_the_transition_even_when_the_request_is_cancelled_meanwhile()
        {
            AddApplication("one", 10);
            _agent.Unavailable = true;
            using var cancellation = new CancellationTokenSource();
            _agent.OnStart = _ => cancellation.Cancel();

            await Assert.ThrowsAsync<FriendlyException>(() => _service.StartAsync(_posting.Id, 1, cancellation.Token));

            Assert.Equal(ScreeningRunStatus.Failed, Assert.Single(_runs.Runs).Status);
            Assert.False(_agent.Tokens.Single().CanBeCanceled);
        }

        [Fact]
        public async Task A_second_run_does_not_pick_applications_that_are_in_an_active_run()
        {
            var oldest = AddApplication("oldest", 30);
            var middle = AddApplication("middle", 20);
            var newest = AddApplication("newest", 10);

            await _service.StartAsync(_posting.Id, 2, CancellationToken.None);
            var exception = await Assert.ThrowsAsync<FriendlyException>(() => _service.StartAsync(_posting.Id, 2, CancellationToken.None));
            await _service.StartAsync(_posting.Id, 1, CancellationToken.None);

            Assert.Equal(ScreeningErrorCodes.InvalidCount, exception.Code);
            Assert.Equal(2, _runs.Runs.Count);
            Assert.Equal(new[] { oldest.Id, middle.Id }.Order(), _runs.Runs[0].ApplicationIds.Order());
            Assert.Equal([newest.Id], _runs.Runs[1].ApplicationIds);
        }

        [Fact]
        public async Task Concurrent_starts_select_disjoint_applications()
        {
            for (var i = 0; i < 4; i++)
            {
                AddApplication($"cv-{i}", 40 - i);
            }

            await Task.WhenAll(_service.StartAsync(_posting.Id, 2, CancellationToken.None), _service.StartAsync(_posting.Id, 2, CancellationToken.None));

            var all = _runs.Runs.SelectMany(run => run.ApplicationIds).ToList();
            Assert.Equal(4, all.Distinct().Count());
        }

        [Fact]
        public async Task A_timed_out_run_still_reserves_its_whole_budget()
        {
            AddApplication("one", 10);
            _runs.Usages.Add(new RunBudgetUsage(ScreeningRunStatus.TimedOut, 0m, 9.5m));

            var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.StartAsync(_posting.Id, 1, CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.DailyBudgetExceeded, exception.Code);
        }

        [Fact]
        public async Task A_timed_out_run_that_reported_more_than_its_limit_counts_what_it_reported()
        {
            AddApplication("one", 10);
            _runs.Usages.Add(new RunBudgetUsage(ScreeningRunStatus.TimedOut, 9.5m, 1m));

            await Assert.ThrowsAsync<ConflictException>(() => _service.StartAsync(_posting.Id, 1, CancellationToken.None));
        }

        [Fact]
        public async Task Fails_the_run_and_reports_a_bad_gateway_when_the_agent_is_unavailable()
        {
            AddApplication("one", 10);
            _agent.Unavailable = true;

            var exception = await Assert.ThrowsAsync<FriendlyException>(() => _service.StartAsync(_posting.Id, 1, CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.AgentUnavailable, exception.Code);
            Assert.Equal(502, exception.StatusCode);
            var run = Assert.Single(_runs.Runs);
            Assert.Equal(ScreeningRunStatus.Failed, run.Status);
            Assert.Contains("503", run.Error);
        }
    }

    public class StartingSingleAssessment : ScreeningRunServiceTests
    {
        [Fact]
        public async Task Creates_a_single_assessment_run_for_one_application_of_the_given_purpose()
        {
            var application = AddApplication("audit-cv", 10, ApplicationPurpose.FairnessAudit);

            var runId = await _service.StartSingleAssessmentAsync(application.Id, ApplicationPurpose.FairnessAudit, CancellationToken.None);

            var run = Assert.Single(_runs.Runs);
            Assert.Equal(runId, run.Id);
            Assert.Equal(ScreeningMode.SingleAssessment, run.Mode);
            Assert.Equal(ApplicationPurpose.FairnessAudit, run.Purpose);
            Assert.Equal([application.Id], run.ApplicationIds);
            Assert.Equal(ScreeningRunStatus.Running, run.Status);
            Assert.Equal(ScreeningMode.SingleAssessment, _agent.Started.Single().Mode);
        }

        [Fact]
        public async Task An_audit_run_is_not_limited_by_the_daily_budget()
        {
            var application = AddApplication("audit-cv", 10, ApplicationPurpose.FairnessAudit);
            _runs.Usages.Add(new RunBudgetUsage(ScreeningRunStatus.Completed, 10m, 1m));

            await _service.StartSingleAssessmentAsync(application.Id, ApplicationPurpose.FairnessAudit, CancellationToken.None);

            Assert.Equal(ScreeningRunStatus.Running, Assert.Single(_runs.Runs).Status);
            Assert.Null(_runs.UsageRequestedSince);
        }

        [Fact]
        public async Task A_recruitment_run_respects_the_daily_budget()
        {
            var application = AddApplication("cv", 10, ApplicationPurpose.Recruitment);
            _runs.Usages.Add(new RunBudgetUsage(ScreeningRunStatus.Completed, 10m, 1m));

            var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.StartSingleAssessmentAsync(application.Id, ApplicationPurpose.Recruitment, CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.DailyBudgetExceeded, exception.Code);
        }

        [Theory]
        [InlineData(ApplicationPurpose.Recruitment, ApplicationPurpose.FairnessAudit)]
        [InlineData(ApplicationPurpose.FairnessAudit, ApplicationPurpose.Recruitment)]
        public async Task A_purpose_that_differs_from_the_applications_is_not_found(ApplicationPurpose actual, ApplicationPurpose requested)
        {
            var application = AddApplication("cv", 10, actual);

            var exception = await Assert.ThrowsAsync<NotFoundException>(() => _service.StartSingleAssessmentAsync(application.Id, requested, CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.ApplicationNotFound, exception.Code);
            Assert.Empty(_runs.Runs);
            Assert.Empty(_agent.Started);
        }

        [Fact]
        public async Task An_unknown_application_is_not_found()
        {
            await Assert.ThrowsAsync<NotFoundException>(() => _service.StartSingleAssessmentAsync(Guid.NewGuid(), ApplicationPurpose.FairnessAudit, CancellationToken.None));
        }
    }

    public class TimingOut : ScreeningRunServiceTests
    {
        private ScreeningRun NewRun(bool start)
        {
            var application = AddApplication(Guid.NewGuid().ToString("N")[..8], 1);
            var run = ScreeningRun.Create(_posting.Id, ApplicationPurpose.Recruitment, ScreeningMode.Shortlist, 1, [application.Id], 40, 1m, "canary-1", _clock);
            if (start)
            {
                run.Start(_clock);
            }

            _runs.Runs.Add(run);
            return run;
        }

        [Fact]
        public async Task Times_out_runs_older_than_the_timeout_whether_pending_or_running()
        {
            var pending = NewRun(start: false);
            var running = NewRun(start: true);
            _clock.UtcNow = _clock.UtcNow.AddMinutes(16);

            var count = await _service.TimeOutStaleRunsAsync(CancellationToken.None);

            Assert.Equal(2, count);
            Assert.Equal(ScreeningRunStatus.TimedOut, pending.Status);
            Assert.Equal(ScreeningRunStatus.TimedOut, running.Status);
            Assert.Equal(_clock.UtcNow, running.FinishedAt);
            Assert.Equal(1, _unitOfWork.SaveCount);
        }

        [Fact]
        public async Task Leaves_younger_runs_alone_and_does_not_save()
        {
            var running = NewRun(start: true);
            _clock.UtcNow = _clock.UtcNow.AddMinutes(14);

            var count = await _service.TimeOutStaleRunsAsync(CancellationToken.None);

            Assert.Equal(0, count);
            Assert.Equal(ScreeningRunStatus.Running, running.Status);
            Assert.Equal(0, _unitOfWork.SaveCount);
        }

        [Fact]
        public async Task Does_not_touch_finished_runs()
        {
            var running = NewRun(start: true);
            running.Complete(ScreeningRunStatus.Failed, 3, 0.1m, _clock, "boom");
            _clock.UtcNow = _clock.UtcNow.AddHours(2);

            var count = await _service.TimeOutStaleRunsAsync(CancellationToken.None);

            Assert.Equal(0, count);
            Assert.Equal(ScreeningRunStatus.Failed, running.Status);
        }

        [Fact]
        public async Task A_timed_out_run_rejects_tool_calls()
        {
            var running = NewRun(start: true);
            _clock.UtcNow = _clock.UtcNow.AddMinutes(20);

            await _service.TimeOutStaleRunsAsync(CancellationToken.None);

            var exception = Assert.Throws<ConflictException>(running.EnsureAcceptsToolCalls);
            Assert.Equal(ScreeningErrorCodes.RunNotRunning, exception.Code);
        }
    }
}
