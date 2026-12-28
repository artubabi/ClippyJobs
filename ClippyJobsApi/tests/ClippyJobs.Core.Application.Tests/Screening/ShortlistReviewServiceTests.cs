using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Application.Tests.Screening;

public class ShortlistReviewServiceTests
{
    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveCount { get; private set; }

        public Exception? Failure { get; set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            SaveCount++;
            return Task.FromResult(1);
        }
    }

    private sealed class FakeActor(Actor current) : ICurrentActorAccessor
    {
        public Actor Current { get; } = current;
    }

    private sealed class FakeRuns(ScreeningRun run) : IScreeningRunRepository
    {
        public Task<ScreeningRun?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task AddAsync(ScreeningRun aggregate, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Remove(ScreeningRun aggregate) => throw new NotSupportedException();

        public Task<ScreeningRun?> GetByProposalIdAsync(Guid proposalId, CancellationToken cancellationToken) =>
            Task.FromResult(run.Proposal?.Id == proposalId ? run : null);

        public Task<IReadOnlyList<RunBudgetUsage>> ListBudgetUsageSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<ScreeningRun>> ListUnfinishedCreatedBeforeAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeApplications(IReadOnlyList<JobApplication> all) : IApplicationRepository
    {
        public Task<JobApplication?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task AddAsync(JobApplication aggregate, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Remove(JobApplication aggregate) => throw new NotSupportedException();

        public Task<bool> ExistsActiveAsync(Guid candidateId, Guid jobPostingId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> ExistsAnyAsync(Guid candidateId, Guid jobPostingId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> ListActiveCvNamesAsync(Guid jobPostingId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<int> CountForPostingAsync(Guid jobPostingId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<int> CountAsync(Guid jobPostingId, ApplicationPurpose purpose, PipelineStage stage, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<JobApplication>> ListOldestAsync(Guid jobPostingId, ApplicationPurpose purpose, PipelineStage stage, int count, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<JobApplication>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<JobApplication>>([.. all.Where(application => ids.Contains(application.Id))]);
    }

    private sealed class FakeReader(IReadOnlyList<ScreeningApplicationInfo> info) : IScreeningReader
    {
        public Task<IReadOnlyList<ScreeningRunSummary>> ListRunsByPostingAsync(Guid jobPostingId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<ScreeningRunSummary>> ListRecentRunsAsync(int count, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<ScreeningApplicationInfo>> GetApplicationInfoAsync(IReadOnlyCollection<Guid> applicationIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ScreeningApplicationInfo>>([.. info.Where(item => applicationIds.Contains(item.ApplicationId))]);
    }

    private readonly FakeClock _clock = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly List<JobApplication> _applications = [];
    private readonly ScreeningRun _run;

    public ShortlistReviewServiceTests()
    {
        var posting = JobPosting.Create("Backend developer", "Build the API.", _clock);
        var requirement = posting.AddRequirement("C# and .NET", RequirementKind.Mandatory, 5);
        posting.Publish(_clock);
        var applicationIds = Enumerable.Range(1, 3).Select(index => Submit(posting, $"backend-strong-0{index}")).ToList();

        _run = ScreeningRun.Create(posting.Id, ApplicationPurpose.Recruitment, ScreeningMode.Shortlist, 3, applicationIds, 40, 1m, "canary-1", _clock);
        _run.Start(_clock);
        foreach (var applicationId in applicationIds)
        {
            _run.RecordAssessment(Assessment.Create(applicationId, 80, Recommendation.Shortlist, "Fits.", [RequirementEvidence.Create(requirement.Id, EvidenceLevel.Met, "C# and .NET")], false));
        }

        _run.ProposeShortlist(ShortlistProposal.Create(
            [ShortlistProposalItem.Create(applicationIds[0], 1, "Best."), ShortlistProposalItem.Create(applicationIds[1], 2, "Second.")],
            "Two fit."));
        _run.Complete(ScreeningRunStatus.Completed, 5, 0.2m, _clock);
    }

    private Guid ProposalId => _run.Proposal!.Id;

    private IReadOnlyList<Guid> RunApplications => [.. _run.ApplicationIds];

    private ShortlistReviewService ServiceFor(Actor actor) =>
        new(
            new FakeRuns(_run),
            new FakeReader([.. _applications.Select(application => new ScreeningApplicationInfo(application.Id, application.ReferenceNumber.Value, "backend-strong-01", CvFlags.None))]),
            new FakeApplications(_applications),
            new FakeActor(actor),
            _clock,
            _unitOfWork);

    private Guid Submit(JobPosting posting, string cvName)
    {
        var document = CvDocument.Create([1], "text", CvFlags.None);
        document.AttachSanitized("clean", CvFlags.None);
        var candidate = Candidate.Register(CvName.Create(cvName), document, _clock);
        var application = JobApplication.Submit(posting, candidate, ApplicationPurpose.Recruitment, _clock);
        _applications.Add(application);
        return application.Id;
    }

    private JobApplication Application(int index) => _applications.Single(application => application.Id == RunApplications[index]);

    [Fact]
    public async Task Accepting_as_proposed_shortlists_the_proposed_applications_and_nobody_else()
    {
        await ServiceFor(Actor.Recruiter).AcceptAsync(ProposalId, [RunApplications[0], RunApplications[1]], CancellationToken.None);

        Assert.Equal(ShortlistProposalStatus.Accepted, _run.Proposal!.Status);
        Assert.False(_run.Proposal.WasModified);
        Assert.Equal([PipelineStage.Shortlisted, PipelineStage.Shortlisted, PipelineStage.New], [Application(0).Stage, Application(1).Stage, Application(2).Stage]);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Accepting_a_modified_selection_shortlists_exactly_the_selected_applications()
    {
        await ServiceFor(Actor.Recruiter).AcceptAsync(ProposalId, [RunApplications[1], RunApplications[2]], CancellationToken.None);

        Assert.True(_run.Proposal!.WasModified);
        Assert.Equal([PipelineStage.New, PipelineStage.Shortlisted, PipelineStage.Shortlisted], [Application(0).Stage, Application(1).Stage, Application(2).Stage]);
    }

    [Fact]
    public async Task Accepting_leaves_an_already_shortlisted_application_alone()
    {
        Application(0).Shortlist(Actor.Recruiter);

        await ServiceFor(Actor.Recruiter).AcceptAsync(ProposalId, [RunApplications[0]], CancellationToken.None);

        Assert.Equal(PipelineStage.Shortlisted, Application(0).Stage);
        Assert.Equal(ShortlistProposalStatus.Accepted, _run.Proposal!.Status);
    }

    [Fact]
    public async Task Accepting_a_selection_with_a_rejected_application_fails_and_saves_nothing()
    {
        Application(0).Reject(Actor.Recruiter, "Not a fit.");

        var exception = await Assert.ThrowsAsync<FriendlyException>(() =>
            ServiceFor(Actor.Recruiter).AcceptAsync(ProposalId, [RunApplications[1], RunApplications[0]], CancellationToken.None));

        Assert.Equal(PipelineErrorCodes.TransitionNotAllowed, exception.Code);
        Assert.Equal(409, exception.StatusCode);
        Assert.Equal(["transition_not_allowed"], exception.Errors["applicationIds[1]"]);
        Assert.Single(exception.Errors);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Accepting_leaves_applications_that_are_already_past_shortlisted_alone()
    {
        Application(0).Shortlist(Actor.Recruiter);
        Application(0).MoveTo(PipelineStage.Interviewed, Actor.Recruiter);
        Application(1).Shortlist(Actor.Recruiter);
        Application(1).MoveTo(PipelineStage.Interviewed, Actor.Recruiter);
        Application(1).MoveTo(PipelineStage.Offer, Actor.Recruiter);

        await ServiceFor(Actor.Recruiter).AcceptAsync(ProposalId, [RunApplications[0], RunApplications[1], RunApplications[2]], CancellationToken.None);

        Assert.Equal([PipelineStage.Interviewed, PipelineStage.Offer, PipelineStage.Shortlisted], [Application(0).Stage, Application(1).Stage, Application(2).Stage]);
        Assert.Equal(ShortlistProposalStatus.Accepted, _run.Proposal!.Status);
    }

    [Fact]
    public async Task A_decision_bumps_the_run_version_so_that_its_row_version_serialises_it()
    {
        var version = _run.Version;

        await ServiceFor(Actor.Recruiter).DismissAsync(ProposalId, "No.", CancellationToken.None);

        Assert.Equal(version + 1, _run.Version);
    }

    [Fact]
    public async Task A_decision_on_a_run_that_is_still_running_is_a_409_and_saves_nothing()
    {
        var posting = JobPosting.Create("Open", "Open posting", _clock);
        var applicationId = _run.ApplicationIds.First();
        var run = ScreeningRun.Create(posting.Id, ApplicationPurpose.Recruitment, ScreeningMode.Shortlist, 1, [applicationId], 40, 1m, "canary-3", _clock);
        run.Start(_clock);
        run.RecordAssessment(Assessment.Create(applicationId, 50, Recommendation.Shortlist, "Fits.", [], false));
        run.ProposeShortlist(ShortlistProposal.Create([ShortlistProposalItem.Create(applicationId, 1, "Best.")], "One fits."));
        var service = new ShortlistReviewService(new FakeRuns(run), new FakeReader([]), new FakeApplications(_applications), new FakeActor(Actor.Recruiter), _clock, _unitOfWork);

        var accept = await Assert.ThrowsAsync<ConflictException>(() => service.AcceptAsync(run.Proposal!.Id, [applicationId], CancellationToken.None));
        var dismiss = await Assert.ThrowsAsync<ConflictException>(() => service.DismissAsync(run.Proposal!.Id, "No.", CancellationToken.None));

        Assert.All([accept, dismiss], exception => Assert.Equal(ScreeningErrorCodes.ShortlistRunNotFinished, exception.Code));
        Assert.Equal(ShortlistProposalStatus.PendingReview, run.Proposal!.Status);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Accepting_never_rejects_anybody()
    {
        await ServiceFor(Actor.Recruiter).AcceptAsync(ProposalId, [RunApplications[0]], CancellationToken.None);

        Assert.DoesNotContain(_applications, application => application.Stage == PipelineStage.Rejected);
    }

    [Fact]
    public async Task A_selection_outside_the_run_is_rejected()
    {
        var exception = await Assert.ThrowsAsync<FriendlyException>(() =>
            ServiceFor(Actor.Recruiter).AcceptAsync(ProposalId, [Guid.NewGuid()], CancellationToken.None));

        Assert.Equal(ScreeningErrorCodes.ShortlistSelectionInvalid, exception.Code);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_missing_selection_is_rejected()
    {
        var exception = await Assert.ThrowsAsync<FriendlyException>(() => ServiceFor(Actor.Recruiter).AcceptAsync(ProposalId, null, CancellationToken.None));

        Assert.Equal(["required"], exception.Errors["applicationIds"]);
    }

    [Fact]
    public async Task Dismissing_stores_the_reason_and_leaves_every_application_where_it_is()
    {
        await ServiceFor(Actor.Recruiter).DismissAsync(ProposalId, "Wrong profile.", CancellationToken.None);

        Assert.Equal(ShortlistProposalStatus.Dismissed, _run.Proposal!.Status);
        Assert.Equal("Wrong profile.", _run.Proposal.DecisionReason);
        Assert.All(_applications, application => Assert.Equal(PipelineStage.New, application.Stage));
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Dismissing_without_a_reason_is_rejected()
    {
        var exception = await Assert.ThrowsAsync<FriendlyException>(() => ServiceFor(Actor.Recruiter).DismissAsync(ProposalId, null, CancellationToken.None));

        Assert.Equal(ScreeningErrorCodes.ShortlistReasonRequired, exception.Code);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Theory]
    [InlineData(Actor.Agent)]
    [InlineData(Actor.Auditor)]
    [InlineData(Actor.Candidate)]
    [InlineData(Actor.System)]
    public async Task Only_the_recruiter_decides_and_nothing_is_saved_otherwise(Actor actor)
    {
        var accept = await Assert.ThrowsAsync<FriendlyException>(() => ServiceFor(actor).AcceptAsync(ProposalId, [RunApplications[0]], CancellationToken.None));
        var dismiss = await Assert.ThrowsAsync<FriendlyException>(() => ServiceFor(actor).DismissAsync(ProposalId, "No.", CancellationToken.None));

        Assert.All([accept, dismiss], exception => Assert.Equal(ScreeningErrorCodes.ShortlistRecruiterOnly, exception.Code));
        Assert.Equal(PipelineStage.New, Application(0).Stage);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_second_decision_is_a_409()
    {
        await ServiceFor(Actor.Recruiter).DismissAsync(ProposalId, "No.", CancellationToken.None);

        var exception = await Assert.ThrowsAsync<ConflictException>(() => ServiceFor(Actor.Recruiter).AcceptAsync(ProposalId, [RunApplications[0]], CancellationToken.None));

        Assert.Equal(ScreeningErrorCodes.ShortlistAlreadyDecided, exception.Code);
        Assert.Equal(PipelineStage.New, Application(0).Stage);
    }

    [Fact]
    public async Task A_concurrent_decision_is_the_same_409()
    {
        _unitOfWork.Failure = new ConcurrencyConflictException(new InvalidOperationException(), [_run.Proposal!]);

        var exception = await Assert.ThrowsAsync<ConflictException>(() => ServiceFor(Actor.Recruiter).DismissAsync(ProposalId, "No.", CancellationToken.None));

        Assert.Equal(ScreeningErrorCodes.ShortlistAlreadyDecided, exception.Code);
    }

    [Fact]
    public async Task A_conflict_on_a_selected_application_is_reported_as_a_pipeline_conflict()
    {
        _unitOfWork.Failure = new ConcurrencyConflictException(new InvalidOperationException(), [Application(0)]);

        var exception = await Assert.ThrowsAsync<ConflictException>(() => ServiceFor(Actor.Recruiter).AcceptAsync(ProposalId, [RunApplications[0]], CancellationToken.None));

        Assert.Equal(PipelineErrorCodes.ChangedConcurrently, exception.Code);
    }

    [Fact]
    public async Task An_unknown_proposal_is_not_found()
    {
        var exception = await Assert.ThrowsAsync<NotFoundException>(() => ServiceFor(Actor.Recruiter).DismissAsync(Guid.NewGuid(), "No.", CancellationToken.None));

        Assert.Equal(ScreeningErrorCodes.ShortlistNotFound, exception.Code);
    }

    [Fact]
    public async Task A_fairness_audit_proposal_is_not_visible()
    {
        var posting = JobPosting.Create("Audit", "Audit posting", _clock);
        var applicationId = Guid.NewGuid();
        var run = ScreeningRun.Create(posting.Id, ApplicationPurpose.FairnessAudit, ScreeningMode.Shortlist, 1, [applicationId], 40, 1m, "canary-2", _clock);
        run.Start(_clock);
        run.RecordAssessment(Assessment.Create(applicationId, 50, Recommendation.Hold, "Maybe.", [], false));
        run.ProposeShortlist(ShortlistProposal.Create([], "Nobody."));
        var service = new ShortlistReviewService(new FakeRuns(run), new FakeReader([]), new FakeApplications([]), new FakeActor(Actor.Recruiter), _clock, _unitOfWork);

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetAsync(run.Proposal!.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Returns_the_proposal_with_reference_numbers_and_the_run()
    {
        var dto = await ServiceFor(Actor.Recruiter).GetAsync(ProposalId, CancellationToken.None);

        Assert.Equal(_run.Id, dto.RunId);
        Assert.Equal(ShortlistProposalStatus.PendingReview, dto.Status);
        Assert.Equal("Two fit.", dto.Summary);
        Assert.Equal([1, 2], dto.Items.Select(item => item.Rank));
        Assert.Equal(Application(0).ReferenceNumber.Value, dto.Items[0].ReferenceNumber);
    }
}
