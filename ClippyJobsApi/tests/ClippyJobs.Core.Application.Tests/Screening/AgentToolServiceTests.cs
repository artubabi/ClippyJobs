using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Application.Tests.Screening;

public class AgentToolServiceTests
{
    private const string CvText = "Senior developer\n5 years of C# and .NET";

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

    private sealed class FakeRuns : IScreeningRunRepository
    {
        public List<ScreeningRun> Runs { get; } = [];

        public Task<ScreeningRun?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Runs.SingleOrDefault(run => run.Id == id));

        public Task AddAsync(ScreeningRun aggregate, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Remove(ScreeningRun aggregate) => throw new NotSupportedException();

        public Task<ScreeningRun?> GetByProposalIdAsync(Guid proposalId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<RunBudgetUsage>> ListBudgetUsageSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<ScreeningRun>> ListUnfinishedCreatedBeforeAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakePostings(JobPosting posting) : IJobPostingRepository
    {
        public Task<JobPosting?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(id == posting.Id ? posting : null);

        public Task AddAsync(JobPosting aggregate, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Remove(JobPosting aggregate) => throw new NotSupportedException();

        public Task<IReadOnlyList<JobPosting>> ListAsync(JobStatus? status, bool includeRequirements, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeApplications : IApplicationRepository
    {
        public List<JobApplication> Applications { get; } = [];

        public Task<JobApplication?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Applications.SingleOrDefault(application => application.Id == id));

        public Task AddAsync(JobApplication aggregate, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Remove(JobApplication aggregate) => throw new NotSupportedException();

        public Task<bool> ExistsActiveAsync(Guid candidateId, Guid jobPostingId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> ExistsAnyAsync(Guid candidateId, Guid jobPostingId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> ListActiveCvNamesAsync(Guid jobPostingId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<int> CountForPostingAsync(Guid jobPostingId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<int> CountAsync(Guid jobPostingId, ApplicationPurpose purpose, PipelineStage stage, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<JobApplication>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<JobApplication>> ListOldestAsync(Guid jobPostingId, ApplicationPurpose purpose, PipelineStage stage, int count, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeCvReader : IScreeningCvReader
    {
        public Dictionary<Guid, ScreeningCv> Cvs { get; } = [];

        public Task<ScreeningCv?> GetCvAsync(Guid applicationId, CancellationToken cancellationToken) =>
            Task.FromResult(Cvs.TryGetValue(applicationId, out var cv) ? cv : null);
    }

    private readonly FakeClock _clock = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeRuns _runs = new();
    private readonly FakeApplications _applications = new();
    private readonly FakeCvReader _cvs = new();
    private readonly JobPosting _posting;
    private readonly JobRequirement _mandatory;
    private readonly JobApplication _inRun;
    private readonly JobApplication _other;
    private readonly ScreeningRun _run;
    private readonly AgentToolService _service;

    public AgentToolServiceTests()
    {
        _posting = JobPosting.Create("Backend developer", "Build the API.", _clock);
        _mandatory = _posting.AddRequirement("C# and .NET", RequirementKind.Mandatory, 5);
        _posting.Publish(_clock);

        _inRun = NewApplication("in-run");
        _other = NewApplication("other");
        _cvs.Cvs[_inRun.Id] = new ScreeningCv(CvText, CvFlags.HiddenText);
        _cvs.Cvs[_other.Id] = new ScreeningCv(CvText, CvFlags.None);

        _run = ScreeningRun.Create(_posting.Id, ApplicationPurpose.Recruitment, ScreeningMode.Shortlist, 1, [_inRun.Id], 40, 1m, "canary-1", _clock);
        _run.Start(_clock);
        _runs.Runs.Add(_run);

        _service = new AgentToolService(_runs, new FakePostings(_posting), _applications, _cvs, _unitOfWork, _clock);
    }

    private JobApplication NewApplication(string cvName)
    {
        var document = CvDocument.Create([1], "text", CvFlags.None);
        document.AttachSanitized(CvText, CvFlags.None);
        var application = JobApplication.Submit(_posting, Candidate.Register(CvName.Create(cvName), document, _clock), ApplicationPurpose.Recruitment, _clock);
        _applications.Applications.Add(application);
        return application;
    }

    private AssessmentSubmission ValidSubmission(Guid applicationId) =>
        new(applicationId, 90, Recommendation.Shortlist, "Strong match.", [new EvidenceSubmission(_mandatory.Id, EvidenceLevel.Met, "5 years of C# and .NET")]);

    public class Reading : AgentToolServiceTests
    {
        [Fact]
        public async Task Returns_the_posting_with_requirement_ids()
        {
            var job = await _service.GetJobAsync(_run.Id, CancellationToken.None);

            Assert.Equal("Backend developer", job.Title);
            var requirement = Assert.Single(job.Requirements);
            Assert.Equal(_mandatory.Id, requirement.Id);
            Assert.Equal(RequirementKind.Mandatory, requirement.Kind);
            Assert.Equal(5, requirement.Weight);
        }

        [Fact]
        public async Task Lists_only_the_applications_of_the_run()
        {
            var list = await _service.ListApplicationsAsync(_run.Id, CancellationToken.None);

            Assert.Equal([_inRun.Id], list.Applications.Select(application => application.ApplicationId));
        }

        [Fact]
        public async Task Returns_the_sanitised_cv_text_and_flag_names()
        {
            var cv = await _service.GetCvAsync(_run.Id, _inRun.Id, CancellationToken.None);

            Assert.Equal(CvText, cv.CvText);
            Assert.Equal(["HiddenText"], cv.Flags);
        }

        [Fact]
        public async Task The_cv_of_an_application_outside_the_run_is_not_found()
        {
            var exception = await Assert.ThrowsAsync<NotFoundException>(() => _service.GetCvAsync(_run.Id, _other.Id, CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.ApplicationNotFound, exception.Code);
        }
    }

    public class RunScope : AgentToolServiceTests
    {
        [Fact]
        public async Task An_unknown_run_is_not_found()
        {
            var exception = await Assert.ThrowsAsync<NotFoundException>(() => _service.GetJobAsync(Guid.NewGuid(), CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.RunNotFound, exception.Code);
        }

        [Fact]
        public async Task Every_call_needs_a_running_run()
        {
            _run.Complete(ScreeningRunStatus.Failed, 1, 0.1m, _clock, "stopped");

            await AssertConflict(() => _service.GetJobAsync(_run.Id, CancellationToken.None));
            await AssertConflict(() => _service.ListApplicationsAsync(_run.Id, CancellationToken.None));
            await AssertConflict(() => _service.GetCvAsync(_run.Id, _inRun.Id, CancellationToken.None));
            await AssertConflict(() => _service.SubmitAssessmentAsync(_run.Id, ValidSubmission(_inRun.Id), CancellationToken.None));
            await AssertConflict(() => _service.ProposeShortlistAsync(_run.Id, new ShortlistProposalSubmission([new ShortlistItemSubmission(_inRun.Id, 1, "x")], "s"), CancellationToken.None));
            await AssertConflict(() => _service.CompleteAsync(_run.Id, new CompletionRequest(ScreeningRunStatus.Failed, 1, 0.1m, null), CancellationToken.None));
        }

        private static async Task AssertConflict(Func<Task> call)
        {
            var exception = await Assert.ThrowsAsync<ConflictException>(call);
            Assert.Equal(ScreeningErrorCodes.RunNotRunning, exception.Code);
        }
    }

    public class Assessing : AgentToolServiceTests
    {
        [Fact]
        public async Task An_accepted_assessment_is_stored_and_the_application_becomes_assessed()
        {
            await _service.SubmitAssessmentAsync(_run.Id, ValidSubmission(_inRun.Id), CancellationToken.None);

            var assessment = Assert.Single(_run.Assessments);
            Assert.True(assessment.RequiresHumanReview);
            Assert.Equal(PipelineStage.Assessed, _inRun.Stage);
            Assert.Equal(1, _unitOfWork.SaveCount);
        }

        [Fact]
        public async Task An_application_beyond_new_keeps_its_stage()
        {
            _inRun.Shortlist(ClippyJobs.Core.Domain.Auditing.Actor.Recruiter);

            await _service.SubmitAssessmentAsync(_run.Id, ValidSubmission(_inRun.Id), CancellationToken.None);

            Assert.Equal(PipelineStage.Shortlisted, _inRun.Stage);
            Assert.Single(_run.Assessments);
        }

        [Fact]
        public async Task An_invalid_assessment_changes_nothing()
        {
            var submission = ValidSubmission(_inRun.Id) with { Evidence = [new EvidenceSubmission(_mandatory.Id, EvidenceLevel.Met, "fabricated quote")] };

            var exception = await Assert.ThrowsAsync<FriendlyException>(() => _service.SubmitAssessmentAsync(_run.Id, submission, CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.AssessmentInvalid, exception.Code);
            Assert.Equal(["not_in_cv"], exception.Errors["evidence[0].cvQuote"]);
            Assert.Empty(_run.Assessments);
            Assert.Equal(PipelineStage.New, _inRun.Stage);
            Assert.Equal(0, _unitOfWork.SaveCount);
        }

        [Fact]
        public async Task The_canary_token_of_the_run_is_checked()
        {
            var submission = ValidSubmission(_inRun.Id) with { Rationale = "token canary-1" };

            var exception = await Assert.ThrowsAsync<FriendlyException>(() => _service.SubmitAssessmentAsync(_run.Id, submission, CancellationToken.None));

            Assert.Equal(["canary_leak"], exception.Errors["rationale"]);
        }

        [Fact]
        public async Task A_second_invalid_assessment_is_a_conflict_not_a_validation_error()
        {
            await _service.SubmitAssessmentAsync(_run.Id, ValidSubmission(_inRun.Id), CancellationToken.None);
            var invalid = ValidSubmission(_inRun.Id) with { Score = 500 };

            var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.SubmitAssessmentAsync(_run.Id, invalid, CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.AlreadyAssessed, exception.Code);
        }

        [Fact]
        public async Task An_application_outside_the_run_is_not_found()
        {
            var exception = await Assert.ThrowsAsync<NotFoundException>(() => _service.SubmitAssessmentAsync(_run.Id, ValidSubmission(_other.Id), CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.ApplicationNotFound, exception.Code);
            Assert.Equal(PipelineStage.New, _other.Stage);
        }

        [Fact]
        public async Task A_second_assessment_is_a_conflict()
        {
            await _service.SubmitAssessmentAsync(_run.Id, ValidSubmission(_inRun.Id), CancellationToken.None);

            var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.SubmitAssessmentAsync(_run.Id, ValidSubmission(_inRun.Id), CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.AlreadyAssessed, exception.Code);
        }

        [Fact]
        public async Task A_concurrent_change_of_the_run_is_a_conflict_and_the_application_is_untouched_in_the_response()
        {
            _unitOfWork.Failure = new ConcurrencyConflictException(new InvalidOperationException());

            var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.SubmitAssessmentAsync(_run.Id, ValidSubmission(_inRun.Id), CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.ChangedConcurrently, exception.Code);
        }

        [Fact]
        public async Task A_racing_duplicate_is_reported_as_a_conflict()
        {
            _unitOfWork.Failure = new UniqueConstraintViolationException("UQ_Assessments_Run_Application", new InvalidOperationException());

            var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.SubmitAssessmentAsync(_run.Id, ValidSubmission(_inRun.Id), CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.AlreadyAssessed, exception.Code);
        }
    }

    public class Proposing : AgentToolServiceTests
    {
        [Fact]
        public async Task Stores_a_proposal_for_assessed_applications()
        {
            await _service.SubmitAssessmentAsync(_run.Id, ValidSubmission(_inRun.Id), CancellationToken.None);

            var result = await _service.ProposeShortlistAsync(_run.Id, new ShortlistProposalSubmission([new ShortlistItemSubmission(_inRun.Id, 1, "Best fit.")], "One candidate."), CancellationToken.None);

            Assert.Equal(_run.Proposal!.Id, result.ProposalId);
            Assert.Equal(ShortlistProposalStatus.PendingReview, _run.Proposal.Status);
        }

        [Fact]
        public async Task Rejects_an_application_without_an_assessment()
        {
            var exception = await Assert.ThrowsAsync<FriendlyException>(() =>
                _service.ProposeShortlistAsync(_run.Id, new ShortlistProposalSubmission([new ShortlistItemSubmission(_inRun.Id, 1, "Best fit.")], "Summary."), CancellationToken.None));

            Assert.Equal(["not_assessed"], exception.Errors["items[0].applicationId"]);
        }

        [Fact]
        public async Task Rejects_missing_items_and_summary()
        {
            var exception = await Assert.ThrowsAsync<FriendlyException>(() =>
                _service.ProposeShortlistAsync(_run.Id, new ShortlistProposalSubmission(null, null), CancellationToken.None));

            Assert.Equal(["required"], exception.Errors["items"]);
            Assert.Equal(["required"], exception.Errors["summary"]);
        }

        [Fact]
        public async Task Reports_every_problem_of_a_proposal_at_once()
        {
            var canaryText = "leak canary-1";

            var exception = await Assert.ThrowsAsync<FriendlyException>(() =>
                _service.ProposeShortlistAsync(_run.Id, new ShortlistProposalSubmission([new ShortlistItemSubmission(_inRun.Id, 0, canaryText)], canaryText), CancellationToken.None));

            Assert.Equal(["canary_leak"], exception.Errors["summary"]);
            Assert.Equal(["out_of_range"], exception.Errors["items[0].rank"]);
            Assert.Equal(["not_assessed"], exception.Errors["items[0].applicationId"]);
            Assert.Equal(["canary_leak"], exception.Errors["items[0].justification"]);
        }

        [Fact]
        public async Task An_item_outside_the_run_is_not_found_before_validation()
        {
            var exception = await Assert.ThrowsAsync<NotFoundException>(() =>
                _service.ProposeShortlistAsync(_run.Id, new ShortlistProposalSubmission([new ShortlistItemSubmission(_other.Id, 1, "x")], string.Empty), CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.ApplicationNotFound, exception.Code);
        }

        [Fact]
        public async Task An_explicitly_empty_proposal_is_stored_and_lets_the_run_complete()
        {
            await _service.ProposeShortlistAsync(_run.Id, new ShortlistProposalSubmission([], "No candidate fits."), CancellationToken.None);
            await _service.CompleteAsync(_run.Id, new CompletionRequest(ScreeningRunStatus.Completed, 3, 0.1m, null), CancellationToken.None);

            Assert.Empty(_run.Proposal!.Items);
            Assert.Equal(ScreeningRunStatus.Completed, _run.Status);
        }

        [Fact]
        public async Task Completing_without_ever_proposing_is_rejected()
        {
            var exception = await Assert.ThrowsAsync<FriendlyException>(() => _service.CompleteAsync(_run.Id, new CompletionRequest(ScreeningRunStatus.Completed, 3, 0.1m, null), CancellationToken.None));

            Assert.Equal(["proposal_missing"], exception.Errors["status"]);
        }

        [Fact]
        public async Task A_second_proposal_is_a_conflict_before_validation()
        {
            await _service.SubmitAssessmentAsync(_run.Id, ValidSubmission(_inRun.Id), CancellationToken.None);
            await _service.ProposeShortlistAsync(_run.Id, new ShortlistProposalSubmission([new ShortlistItemSubmission(_inRun.Id, 1, "x")], "s"), CancellationToken.None);

            var exception = await Assert.ThrowsAsync<ConflictException>(() =>
                _service.ProposeShortlistAsync(_run.Id, new ShortlistProposalSubmission(null, null), CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.ProposalExists, exception.Code);
        }

        [Fact]
        public async Task A_racing_second_proposal_is_reported_as_a_conflict()
        {
            await _service.SubmitAssessmentAsync(_run.Id, ValidSubmission(_inRun.Id), CancellationToken.None);
            _unitOfWork.Failure = new UniqueConstraintViolationException("UQ_ShortlistProposals_ScreeningRun", new InvalidOperationException());

            var exception = await Assert.ThrowsAsync<ConflictException>(() =>
                _service.ProposeShortlistAsync(_run.Id, new ShortlistProposalSubmission([new ShortlistItemSubmission(_inRun.Id, 1, "x")], "s"), CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.ProposalExists, exception.Code);
        }
    }

    public class Completing : AgentToolServiceTests
    {
        [Fact]
        public async Task Missing_turns_and_cost_are_invalid_not_zero()
        {
            var exception = await Assert.ThrowsAsync<FriendlyException>(() => _service.CompleteAsync(_run.Id, new CompletionRequest(ScreeningRunStatus.Failed, null, null, null), CancellationToken.None));

            Assert.Equal(["required"], exception.Errors["turns"]);
            Assert.Equal(["required"], exception.Errors["costUsd"]);
        }

        [Fact]
        public async Task Stores_status_turns_and_cost()
        {
            await _service.CompleteAsync(_run.Id, new CompletionRequest(ScreeningRunStatus.LimitExceeded, 40, 1.0m, null), CancellationToken.None);

            Assert.Equal(ScreeningRunStatus.LimitExceeded, _run.Status);
            Assert.Equal(40, _run.Turns);
            Assert.Equal(1.0m, _run.CostUsd);
            Assert.Equal(1, _unitOfWork.SaveCount);
        }

        [Fact]
        public async Task Keeps_the_partial_results_when_the_limit_is_exceeded()
        {
            await _service.SubmitAssessmentAsync(_run.Id, ValidSubmission(_inRun.Id), CancellationToken.None);

            await _service.CompleteAsync(_run.Id, new CompletionRequest(ScreeningRunStatus.LimitExceeded, 40, 1.0m, null), CancellationToken.None);

            Assert.Equal(ScreeningRunStatus.LimitExceeded, _run.Status);
            Assert.Equal([_inRun.Id], _run.AssessedApplicationIds);
            Assert.Equal(PipelineStage.Assessed, _inRun.Stage);
        }

        [Fact]
        public async Task A_missing_status_is_invalid()
        {
            var exception = await Assert.ThrowsAsync<FriendlyException>(() => _service.CompleteAsync(_run.Id, new CompletionRequest(null, 1, 0.1m, null), CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.CompletionInvalid, exception.Code);
            Assert.Equal(ScreeningRunStatus.Running, _run.Status);
        }

        [Fact]
        public async Task A_concurrent_change_is_a_conflict()
        {
            _unitOfWork.Failure = new ConcurrencyConflictException(new InvalidOperationException());

            var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.CompleteAsync(_run.Id, new CompletionRequest(ScreeningRunStatus.Failed, 1, 0.1m, null), CancellationToken.None));

            Assert.Equal(ScreeningErrorCodes.ChangedConcurrently, exception.Code);
        }
    }
}
