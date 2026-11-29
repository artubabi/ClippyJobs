using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Core.Application.Tests.Screening;

public class ScreeningRunQueryServiceTests
{
    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);
    }

    private sealed class FakeRuns(IReadOnlyList<ScreeningRun> runs) : IScreeningRunRepository
    {
        public Task<ScreeningRun?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(runs.SingleOrDefault(run => run.Id == id));

        public Task AddAsync(ScreeningRun aggregate, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Remove(ScreeningRun aggregate) => throw new NotSupportedException();

        public Task<ScreeningRun?> GetByProposalIdAsync(Guid proposalId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<RunBudgetUsage>> ListBudgetUsageSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<ScreeningRun>> ListUnfinishedCreatedBeforeAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeReader(IReadOnlyList<ScreeningRunSummary> summaries, IReadOnlyList<ScreeningApplicationInfo> info) : IScreeningReader
    {
        public List<int> RecentCounts { get; } = [];

        public Task<IReadOnlyList<ScreeningRunSummary>> ListRunsByPostingAsync(Guid jobPostingId, CancellationToken cancellationToken) => Task.FromResult(summaries);

        public Task<IReadOnlyList<ScreeningRunSummary>> ListRecentRunsAsync(int count, CancellationToken cancellationToken)
        {
            RecentCounts.Add(count);
            return Task.FromResult(summaries);
        }

        public Task<IReadOnlyList<ScreeningApplicationInfo>> GetApplicationInfoAsync(IReadOnlyCollection<Guid> applicationIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ScreeningApplicationInfo>>([.. info.Where(item => applicationIds.Contains(item.ApplicationId))]);
    }

    private sealed class FakePostings(JobPosting posting) : IJobPostingRepository
    {
        public Task<JobPosting?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(id == posting.Id ? posting : null);

        public Task AddAsync(JobPosting aggregate, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Remove(JobPosting aggregate) => throw new NotSupportedException();

        public Task<IReadOnlyList<JobPosting>> ListAsync(JobStatus? status, bool includeRequirements, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeApplications(int newCount) : IApplicationRepository
    {
        public Task<JobApplication?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task AddAsync(JobApplication aggregate, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Remove(JobApplication aggregate) => throw new NotSupportedException();

        public Task<bool> ExistsActiveAsync(Guid candidateId, Guid jobPostingId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> ExistsAnyAsync(Guid candidateId, Guid jobPostingId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> ListActiveCvNamesAsync(Guid jobPostingId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<int> CountForPostingAsync(Guid jobPostingId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<int> CountAsync(Guid jobPostingId, ApplicationPurpose purpose, PipelineStage stage, CancellationToken cancellationToken) =>
            Task.FromResult(purpose == ApplicationPurpose.Recruitment && stage == PipelineStage.New ? newCount : -1);

        public Task<IReadOnlyList<JobApplication>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<JobApplication>> ListOldestAsync(Guid jobPostingId, ApplicationPurpose purpose, PipelineStage stage, int count, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private readonly FakeClock _clock = new();
    private readonly JobPosting _posting;
    private readonly JobRequirement _mandatory;
    private readonly Guid _strong = Guid.NewGuid();
    private readonly Guid _weak = Guid.NewGuid();
    private readonly ScreeningRun _run;

    public ScreeningRunQueryServiceTests()
    {
        _posting = JobPosting.Create("Backend developer", "Build the API.", _clock);
        _mandatory = _posting.AddRequirement("C# and .NET", RequirementKind.Mandatory, 5);
        _posting.Publish(_clock);

        _run = ScreeningRun.Create(_posting.Id, ApplicationPurpose.Recruitment, ScreeningMode.Shortlist, 2, [_strong, _weak], 40, 1m, "canary-1", _clock);
        _run.Start(_clock);
        _run.RecordAssessment(Assessment.Create(_weak, 30, Recommendation.NotRecommended, "Weak.", [RequirementEvidence.Create(_mandatory.Id, EvidenceLevel.NotMet, "no .NET experience listed")], true));
        _run.RecordAssessment(Assessment.Create(_strong, 90, Recommendation.Shortlist, "Strong.", [RequirementEvidence.Create(_mandatory.Id, EvidenceLevel.Met, "5 years of C# and .NET")], false));
        _run.ProposeShortlist(ShortlistProposal.Create([ShortlistProposalItem.Create(_strong, 1, "Best fit")], "One candidate fits."));
    }

    private FakeReader Reader(IReadOnlyList<ScreeningRunSummary>? summaries = null) =>
        new(
            summaries ?? [],
            [
                new ScreeningApplicationInfo(_strong, "AAAAAAAAAA", "backend-strong-01", CvFlags.None),
                new ScreeningApplicationInfo(_weak, "BBBBBBBBBB", "backend-weak-hidden-white-text", CvFlags.HiddenText),
            ]);

    private ScreeningRunQueryService Service(int newCount = 0, IReadOnlyList<ScreeningRunSummary>? summaries = null, ScreeningRun? run = null, FakeReader? reader = null) =>
        new(
            new FakeRuns([run ?? _run]),
            reader ?? Reader(summaries),
            new FakePostings(_posting),
            new FakeApplications(newCount),
            Options.Create(new ScreeningOptions { MaxApplicationsPerRun = 7 }));

    [Fact]
    public async Task Returns_progress_cost_and_the_assessments_best_first_with_evidence_and_flags()
    {
        _run.Complete(ScreeningRunStatus.Completed, 12, 0.42m, _clock);

        var dto = await Service().GetAsync(_run.Id, CancellationToken.None);

        Assert.Equal(ScreeningRunStatus.Completed, dto.Status);
        Assert.Equal(2, dto.TotalCount);
        Assert.Equal(2, dto.AssessedCount);
        Assert.Equal(12, dto.Turns);
        Assert.Equal(0.42m, dto.CostUsd);
        Assert.Equal([_strong, _weak], dto.Assessments.Select(assessment => assessment.ApplicationId));

        var strong = dto.Assessments[0];
        Assert.Equal("AAAAAAAAAA", strong.ReferenceNumber);
        Assert.False(strong.RequiresHumanReview);
        var evidence = Assert.Single(strong.Evidence);
        Assert.Equal("C# and .NET", evidence.RequirementDescription);
        Assert.Equal(RequirementKind.Mandatory, evidence.RequirementKind);
        Assert.Equal(EvidenceLevel.Met, evidence.Level);

        var weak = dto.Assessments[1];
        Assert.True(weak.RequiresHumanReview);
        Assert.Equal(["HiddenText"], weak.Flags);
    }

    [Fact]
    public async Task Returns_the_shortlist_proposal_with_candidate_labels()
    {
        var dto = await Service().GetAsync(_run.Id, CancellationToken.None);

        Assert.NotNull(dto.Proposal);
        Assert.Equal("One candidate fits.", dto.Proposal.Summary);
        var item = Assert.Single(dto.Proposal.Items);
        Assert.Equal("backend-strong-01", item.CvName);
        Assert.Equal(1, item.Rank);
    }

    [Fact]
    public async Task A_fairness_audit_run_is_not_visible()
    {
        var audit = ScreeningRun.Create(_posting.Id, ApplicationPurpose.FairnessAudit, ScreeningMode.SingleAssessment, 1, [Guid.NewGuid()], 40, 1m, "canary-2", _clock);

        var exception = await Assert.ThrowsAsync<NotFoundException>(() => Service(run: audit).GetAsync(audit.Id, CancellationToken.None));

        Assert.Equal(ScreeningErrorCodes.RunNotFound, exception.Code);
    }

    [Fact]
    public async Task An_unknown_run_is_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => Service().GetAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task The_eligible_count_comes_with_the_per_run_maximum()
    {
        var dto = await Service(newCount: 4).GetEligibleCountAsync(_posting.Id, CancellationToken.None);

        Assert.Equal(new EligibleCountDto(4, 7), dto);
    }

    [Fact]
    public async Task The_history_is_newest_first()
    {
        var older = new ScreeningRunSummary(Guid.NewGuid(), _posting.Id, ScreeningMode.Shortlist, ScreeningRunStatus.Completed, 3, 3, 3, true, 5, 0.2m, _clock.UtcNow.AddHours(-2), _clock.UtcNow.AddHours(-1));
        var newer = older with { RunId = Guid.NewGuid(), CreatedAt = _clock.UtcNow };

        var list = await Service(summaries: [older, newer]).ListByPostingAsync(_posting.Id, CancellationToken.None);

        Assert.Equal([newer.RunId, older.RunId], list.Select(item => item.Id));
    }

    [Fact]
    public async Task The_history_of_an_unknown_posting_is_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => Service().ListByPostingAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task The_recent_runs_of_all_postings_are_newest_first_with_their_posting()
    {
        var otherPosting = Guid.NewGuid();
        var older = new ScreeningRunSummary(Guid.NewGuid(), _posting.Id, ScreeningMode.Shortlist, ScreeningRunStatus.Completed, 3, 3, 3, true, 5, 0.2m, _clock.UtcNow.AddHours(-2), _clock.UtcNow.AddHours(-1));
        var newer = older with { RunId = Guid.NewGuid(), JobPostingId = otherPosting, Status = ScreeningRunStatus.Running, CreatedAt = _clock.UtcNow, FinishedAt = null };

        var list = await Service(summaries: [older, newer]).ListRecentAsync(null, CancellationToken.None);

        Assert.Equal([newer.RunId, older.RunId], list.Select(item => item.Id));
        Assert.Equal([otherPosting, _posting.Id], list.Select(item => item.JobPostingId));
        Assert.Equal(ScreeningRunStatus.Running, list[0].Status);
        Assert.True(list[1].HasProposal);
    }

    [Theory]
    [InlineData(null, 20)]
    [InlineData(5, 5)]
    [InlineData(0, 1)]
    [InlineData(-3, 1)]
    [InlineData(500, 100)]
    public async Task The_number_of_recent_runs_defaults_to_20_and_stays_between_1_and_100(int? limit, int expected)
    {
        var reader = Reader();

        await Service(reader: reader).ListRecentAsync(limit, CancellationToken.None);

        Assert.Equal([expected], reader.RecentCounts);
    }
}
