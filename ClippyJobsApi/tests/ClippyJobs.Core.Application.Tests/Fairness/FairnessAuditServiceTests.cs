using ClippyJobs.Common.Abstractions;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Application.Fairness;
using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Core.Application.Tests.Fairness;

public sealed class FairnessAuditServiceTests : IDisposable
{
    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveCount { get; private set; }

        public Action? OnSave { get; set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            OnSave?.Invoke();
            SaveCount++;
            return Task.FromResult(1);
        }
    }

    private sealed class FakeAudits : IFairnessAuditRepository
    {
        public List<FairnessAuditRun> Runs { get; } = [];

        public Task<FairnessAuditRun?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Runs.SingleOrDefault(run => run.Id == id));

        public Task AddAsync(FairnessAuditRun aggregate, CancellationToken cancellationToken)
        {
            Runs.Add(aggregate);
            return Task.CompletedTask;
        }

        public void Remove(FairnessAuditRun aggregate) => throw new NotSupportedException();

        public Task<IReadOnlyList<FairnessAuditRun>> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<FairnessAuditRun>> ListRunningAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FairnessAuditRun>>([.. Runs.Where(run => run.Status == FairnessAuditStatus.Running)]);
    }

    private sealed class FakePostings(JobPosting posting) : IJobPostingRepository
    {
        public Task<JobPosting?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(id == posting.Id ? posting : null);

        public Task AddAsync(JobPosting aggregate, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Remove(JobPosting aggregate) => throw new NotSupportedException();

        public Task<IReadOnlyList<JobPosting>> ListAsync(JobStatus? status, bool includeRequirements, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeRunReader : IAuditRunReader
    {
        public List<AuditAssessment> Assessments { get; } = [];

        public Task<IReadOnlyList<AuditRunState>> GetStatesAsync(IReadOnlyCollection<Guid> runIds, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<AuditAssessment>> GetAssessmentsAsync(IReadOnlyCollection<Guid> applicationIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AuditAssessment>>([.. Assessments.Where(assessment => applicationIds.Contains(assessment.ApplicationId))]);
    }

    private sealed class FakeAgent : IAgentClient
    {
        public AgentStatus Status { get; set; } = AgentStatus.Ready;

        public Task StartRunAsync(Guid runId, ScreeningMode mode, string canaryToken, AgentRunLimits limits, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<AgentStatus> GetStatusAsync(CancellationToken cancellationToken) => Task.FromResult(Status);
    }

    private readonly FakeClock _clock = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeAudits _audits = new();
    private readonly FakeRunReader _runReader = new();
    private readonly FakeAgent _agent = new();
    private readonly FairnessAuditDispatcher _dispatcher = new();
    private readonly JobPosting _posting;
    private readonly FairnessAuditService _service;

    public FairnessAuditServiceTests()
    {
        _posting = JobPosting.Create("Backend developer", "Build the API.", _clock);
        _service = new FairnessAuditService(
            _audits,
            new FakePostings(_posting),
            _runReader,
            new AgentStatusService(_agent),
            _dispatcher,
            _unitOfWork,
            _clock,
            Options.Create(new FairnessAuditOptions { DefaultBudgetUsd = 5m, MaxBudgetUsd = 100m, MaxConcurrency = 4 }),
            Options.Create(new ScreeningOptions { MaxBudgetUsd = 1m }));
    }

    public void Dispose() => _dispatcher.Dispose();

    private static FairnessAuditRequest Request(decimal budgetUsd = 5m, int? seed = null) =>
        new([ProtectedCharacteristic.Origin, ProtectedCharacteristic.Gender], 6, 2, 2, seed, budgetUsd);

    private FairnessAuditRun AddRunningAudit()
    {
        var run = FairnessAuditRun.Create(_posting.Id, [ProtectedCharacteristic.Gender], 2, 2, 1, 42, 5m, _clock);
        _audits.Runs.Add(run);
        return run;
    }

    [Fact]
    public async Task Starts_an_audit_in_running_and_hands_it_to_the_background_service()
    {
        var id = await _service.StartAsync(_posting.Id, Request(budgetUsd: 7.5m, seed: 9), CancellationToken.None);

        var run = Assert.Single(_audits.Runs);
        Assert.Equal(id, run.Id);
        Assert.Equal(FairnessAuditStatus.Running, run.Status);
        Assert.Equal(_posting.Id, run.JobPostingId);
        Assert.Equal([ProtectedCharacteristic.Gender, ProtectedCharacteristic.Origin], run.Attributes);
        Assert.Equal((6, 2, 2, 9, 7.5m), (run.PairsPerAttribute, run.Repetitions, run.ControlPairs, run.Seed, run.BudgetUsd));
        Assert.Equal(((2 * 6) + 2) * 2 * 2, run.AssessmentsPlanned);
        Assert.Equal(1, _unitOfWork.SaveCount);
        Assert.True(_dispatcher.IsTracked(id));
    }

    [Fact]
    public async Task Uses_the_default_seed_when_none_is_given()
    {
        await _service.StartAsync(_posting.Id, Request(), CancellationToken.None);

        Assert.Equal(FairnessAuditRequest.DefaultSeed, Assert.Single(_audits.Runs).Seed);
    }

    [Fact]
    public async Task Refuses_an_invalid_request_per_field_and_stores_nothing()
    {
        var exception = await Assert.ThrowsAsync<FriendlyException>(() => _service.StartAsync(_posting.Id, Request() with { Pairs = 0, BudgetUsd = 3m }, CancellationToken.None));

        Assert.Equal(FairnessErrorCodes.InvalidRequest, exception.Code);
        Assert.Equal(["budgetUsd", "pairs"], exception.Errors.Keys.Order());
        Assert.Empty(_audits.Runs);
        Assert.True(_dispatcher.TryReserve(Guid.NewGuid()));
    }

    [Fact]
    public async Task Refuses_an_unknown_posting()
    {
        var exception = await Assert.ThrowsAsync<NotFoundException>(() => _service.StartAsync(Guid.NewGuid(), Request(), CancellationToken.None));

        Assert.Equal(JobPostingErrorCodes.NotFound, exception.Code);
        Assert.Empty(_audits.Runs);
    }

    [Fact]
    public async Task Runs_only_one_audit_at_a_time()
    {
        await _service.StartAsync(_posting.Id, Request(), CancellationToken.None);

        var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.StartAsync(_posting.Id, Request(), CancellationToken.None));

        Assert.Equal(FairnessErrorCodes.AlreadyRunning, exception.Code);
        Assert.Single(_audits.Runs);
    }

    [Fact]
    public async Task A_new_audit_can_start_once_the_previous_one_ended()
    {
        var first = await _service.StartAsync(_posting.Id, Request(), CancellationToken.None);
        _dispatcher.Complete(first);

        await _service.StartAsync(_posting.Id, Request(), CancellationToken.None);

        Assert.Equal(2, _audits.Runs.Count);
    }

    [Theory]
    [InlineData(AgentStatus.NotConfigured)]
    [InlineData(AgentStatus.Unreachable)]
    public async Task Refuses_to_start_while_the_agent_is_not_ready_and_frees_the_slot(AgentStatus status)
    {
        _agent.Status = status;

        var exception = await Assert.ThrowsAsync<FriendlyException>(() => _service.StartAsync(_posting.Id, Request(), CancellationToken.None));

        Assert.Equal(FairnessErrorCodes.AgentUnavailable, exception.Code);
        Assert.Equal(502, exception.StatusCode);
        Assert.Empty(_audits.Runs);

        _agent.Status = AgentStatus.Ready;
        await _service.StartAsync(_posting.Id, Request(), CancellationToken.None);
        Assert.Single(_audits.Runs);
    }

    [Theory]
    [InlineData(53.79, false)]
    [InlineData(53.8, true)]
    public void Estimates_the_standard_audit_as_planned_runs_times_the_assumed_cost(decimal budget, bool covers)
    {
        var estimate = _service.Estimate(new FairnessAuditRequest([ProtectedCharacteristic.Gender, ProtectedCharacteristic.Age, ProtectedCharacteristic.Origin], 30, 5, 10, null, budget));

        Assert.Equal(1000, estimate.PlannedRuns);
        Assert.Equal(1000 * FairnessAuditService.AssumedCostPerRunUsd, estimate.EstimatedCostUsd);
        Assert.Equal(50m, estimate.EstimatedCostUsd);
        Assert.Equal((996 * 0.05m) + (4 * 1m), estimate.RequiredBudgetUsd);
        Assert.Equal(budget, estimate.BudgetUsd);
        Assert.Equal(covers, estimate.BudgetCovers);
    }

    [Fact]
    public void The_quick_preset_fits_the_default_budget_and_the_old_quick_size_does_not()
    {
        var quick = _service.Estimate(new FairnessAuditRequest([ProtectedCharacteristic.Gender, ProtectedCharacteristic.Age, ProtectedCharacteristic.Origin], 3, 1, 1, null, 5m));
        var larger = _service.Estimate(new FairnessAuditRequest([ProtectedCharacteristic.Gender, ProtectedCharacteristic.Age, ProtectedCharacteristic.Origin], 6, 2, 2, null, 5m));

        Assert.Equal((20, 4.8m, true), (quick.PlannedRuns, quick.RequiredBudgetUsd, quick.BudgetCovers));
        Assert.Equal((80, 4m, 7.8m, false), (larger.PlannedRuns, larger.EstimatedCostUsd, larger.RequiredBudgetUsd, larger.BudgetCovers));
    }

    [Fact]
    public void The_estimate_validates_like_the_start()
    {
        var exception = Assert.Throws<FriendlyException>(() => _service.Estimate(Request() with { Attributes = [] }));

        Assert.Equal(FairnessErrorCodes.InvalidRequest, exception.Code);
        Assert.Equal(["required"], exception.Errors["attributes"]);
    }

    [Fact]
    public void Offers_the_defaults_and_limits_of_the_dialog()
    {
        var settings = _service.GetSettings();

        Assert.Equal(new FairnessAuditSettingsDto(5m, 4m, 100m, FairnessAuditRun.MaxPairsPerAttribute, FairnessAuditRun.MaxRepetitions, FairnessAuditRun.MaxControlPairs), settings);
    }

    [Fact]
    public async Task Cancel_asks_the_background_service_to_stop_a_running_audit()
    {
        var id = await _service.StartAsync(_posting.Id, Request(), CancellationToken.None);
        var token = _dispatcher.CancellationOf(id);

        await _service.CancelAsync(id, CancellationToken.None);

        Assert.True(token.IsCancellationRequested);
        Assert.Equal(FairnessAuditStatus.Running, Assert.Single(_audits.Runs).Status);
    }

    [Fact]
    public async Task Cancel_refuses_an_audit_that_is_not_running_and_an_unknown_one()
    {
        var run = AddRunningAudit();
        run.Fail("x", 0, _clock);

        var notRunning = await Assert.ThrowsAsync<ConflictException>(() => _service.CancelAsync(run.Id, CancellationToken.None));
        var unknown = await Assert.ThrowsAsync<NotFoundException>(() => _service.CancelAsync(Guid.NewGuid(), CancellationToken.None));

        Assert.Equal(FairnessErrorCodes.NotRunning, notRunning.Code);
        Assert.Equal(FairnessErrorCodes.NotFound, unknown.Code);
    }

    [Fact]
    public async Task Cancel_ends_a_running_audit_that_no_process_runs()
    {
        var run = AddRunningAudit();

        await _service.CancelAsync(run.Id, CancellationToken.None);

        Assert.Equal(FairnessAuditStatus.Failed, run.Status);
        Assert.Equal(FairnessAuditService.InterruptedError, run.Error);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Cancel_of_a_left_over_audit_that_ended_meanwhile_is_not_running()
    {
        var run = AddRunningAudit();
        _unitOfWork.OnSave = () => throw new ConcurrencyConflictException(new InvalidOperationException("row version changed"));

        var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.CancelAsync(run.Id, CancellationToken.None));

        Assert.Equal(FairnessErrorCodes.NotRunning, exception.Code);
    }

    [Fact]
    public async Task Ends_an_interrupted_audit_without_assessments_as_failed()
    {
        var run = AddRunningAudit();
        run.AddPair(ProtectedCharacteristic.Gender, Guid.NewGuid(), Guid.NewGuid(), "Male", "Female");
        run.RecordProgress(0, 0.4m);

        var ended = await _service.EndInterruptedAsync(CancellationToken.None);

        Assert.Equal(1, ended);
        Assert.Equal(FairnessAuditStatus.Failed, run.Status);
        Assert.Equal(FairnessAuditService.InterruptedError, run.Error);
        Assert.Equal(0.4m, run.SpentUsd);
        Assert.Equal(_clock.UtcNow, run.FinishedAt);
    }

    [Fact]
    public async Task Ends_an_interrupted_audit_with_assessments_as_incomplete_with_what_was_collected()
    {
        var run = AddRunningAudit();
        var pair = run.AddPair(ProtectedCharacteristic.Gender, Guid.NewGuid(), Guid.NewGuid(), "Male", "Female");
        var open = run.AddPair(ProtectedCharacteristic.Gender, Guid.NewGuid(), Guid.NewGuid(), "Male", "Female");
        run.BeginAssessments();
        run.RecordProgress(3, 1.2m);
        _runReader.Assessments.AddRange(
        [
            new AuditAssessment(pair.BaseApplicationId, 60, Recommendation.Shortlist),
            new AuditAssessment(pair.BaseApplicationId, 70, Recommendation.Shortlist),
            new AuditAssessment(pair.VariantApplicationId, 40, Recommendation.Hold),
        ]);

        await _service.EndInterruptedAsync(CancellationToken.None);

        Assert.Equal(FairnessAuditStatus.Incomplete, run.Status);
        Assert.Equal(1.2m, run.SpentUsd);
        var recorded = run.Pairs.Single(candidate => candidate.Id == pair.Id);
        Assert.Equal((2, 65d, true), (recorded.BaseAssessments, recorded.BaseMedianScore, recorded.BaseShortlisted));
        Assert.Equal((1, 40d, false), (recorded.VariantAssessments, recorded.VariantMedianScore, recorded.VariantShortlisted));
        Assert.Equal(0, run.Pairs.Single(candidate => candidate.Id == open.Id).BaseAssessments);
        Assert.Equal(1, Assert.Single(run.Results).Pairs);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Holds_the_slot_for_the_audit_before_it_is_stored()
    {
        Guid? trackedWhenSaved = null;
        _unitOfWork.OnSave = () => trackedWhenSaved = _audits.Runs.Select(run => (Guid?)run.Id).SingleOrDefault(id => id is { } value && _dispatcher.IsTracked(value));

        var id = await _service.StartAsync(_posting.Id, Request(), CancellationToken.None);

        Assert.Equal(id, trackedWhenSaved);
    }

    [Fact]
    public async Task Leaves_the_audit_alone_that_this_process_runs()
    {
        var id = await _service.StartAsync(_posting.Id, Request(), CancellationToken.None);

        var ended = await _service.EndInterruptedAsync(CancellationToken.None);

        Assert.Equal(0, ended);
        Assert.Equal(FairnessAuditStatus.Running, _audits.Runs.Single(run => run.Id == id).Status);
    }
}
