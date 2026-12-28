using ClippyJobs.Core.Application.Pipeline;
using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Application.Tests.Pipeline;

public class PipelineServiceTests
{
    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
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

    private sealed class FakePostings : IJobPostingRepository
    {
        public List<JobPosting> Postings { get; } = [];

        public Task<JobPosting?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Postings.SingleOrDefault(posting => posting.Id == id));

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

    private sealed class FakeReader : IPipelineReader
    {
        public List<PipelineItem> Items { get; } = [];

        public PipelineStage? RequestedStage { get; private set; }

        public Task<IReadOnlyList<PipelineItem>> ListByPostingAsync(Guid jobPostingId, PipelineStage? stage, CancellationToken cancellationToken)
        {
            RequestedStage = stage;
            return Task.FromResult<IReadOnlyList<PipelineItem>>(Items);
        }

        public PipelineDetail? Detail { get; set; }

        public Assessment? LatestAssessment { get; set; }

        public Task<PipelineDetail?> GetDetailAsync(Guid applicationId, CancellationToken cancellationToken) => Task.FromResult(Detail);

        public Task<Assessment?> GetLatestAssessmentAsync(Guid applicationId, CancellationToken cancellationToken) => Task.FromResult(LatestAssessment);

        public bool HasAssessment { get; set; }

        public Task<bool> HasAssessmentAsync(Guid applicationId, CancellationToken cancellationToken) => Task.FromResult(HasAssessment);

        public Task<CvFile?> GetCvAsync(Guid applicationId, CancellationToken cancellationToken) => Task.FromResult<CvFile?>(null);
    }

    private sealed class FakeAuditTrail : IAuditTrailReader
    {
        public Task<IReadOnlyList<AuditLogEntry>> ListForEntityAsync(string entityType, Guid entityId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AuditLogEntry>>([]);
    }

    private readonly FakeClock _clock = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakePostings _postings = new();
    private readonly FakeApplications _applications = new();
    private readonly FakeReader _reader = new();

    private PipelineService ServiceFor(Actor actor) =>
        new(_applications, _reader, _postings, new FakeAuditTrail(), new FakeActor(actor), _unitOfWork);

    private JobApplication AddApplication(ApplicationPurpose purpose = ApplicationPurpose.Recruitment)
    {
        var posting = JobPosting.Create("Backend", "Build the API", _clock);
        posting.AddRequirement("C#", RequirementKind.Mandatory, 5);
        posting.Publish(_clock);
        var document = CvDocument.Create([1], "text", CvFlags.None);
        document.AttachSanitized("clean", CvFlags.None);
        var candidate = Candidate.Register(CvName.Create("backend-strong-01"), document, _clock);
        var application = JobApplication.Submit(posting, candidate, purpose, _clock);
        _applications.Applications.Add(application);
        return application;
    }

    [Fact]
    public async Task Shortlisting_uses_the_current_actor_and_saves()
    {
        var application = AddApplication();

        await ServiceFor(Actor.Recruiter).ShortlistAsync(application.Id, CancellationToken.None);

        Assert.Equal(PipelineStage.Shortlisted, application.Stage);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Moving_follows_the_requested_stage()
    {
        var application = AddApplication();
        await ServiceFor(Actor.Recruiter).ShortlistAsync(application.Id, CancellationToken.None);

        await ServiceFor(Actor.Recruiter).MoveAsync(application.Id, PipelineStage.Interviewed, CancellationToken.None);

        Assert.Equal(PipelineStage.Interviewed, application.Stage);
    }

    [Theory]
    [InlineData(true, PipelineStage.Assessed)]
    [InlineData(false, PipelineStage.New)]
    public async Task Unshortlisting_looks_up_whether_the_application_was_assessed(bool hasAssessment, PipelineStage expected)
    {
        var application = AddApplication();
        await ServiceFor(Actor.Recruiter).ShortlistAsync(application.Id, CancellationToken.None);
        _reader.HasAssessment = hasAssessment;

        await ServiceFor(Actor.Recruiter).UnshortlistAsync(application.Id, null, CancellationToken.None);

        Assert.Equal(expected, application.Stage);
        Assert.Equal(2, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Unshortlisting_as_the_agent_fails_and_saves_nothing()
    {
        var application = AddApplication();
        await ServiceFor(Actor.Recruiter).ShortlistAsync(application.Id, CancellationToken.None);

        var exception = await Assert.ThrowsAsync<FriendlyException>(() => ServiceFor(Actor.Agent).UnshortlistAsync(application.Id, "Reason", CancellationToken.None));

        Assert.Equal(PipelineErrorCodes.RecruiterOnly, exception.Code);
        Assert.Equal(PipelineStage.Shortlisted, application.Stage);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Unshortlisting_an_unknown_application_is_not_found()
    {
        var exception = await Assert.ThrowsAsync<NotFoundException>(() => ServiceFor(Actor.Recruiter).UnshortlistAsync(Guid.NewGuid(), null, CancellationToken.None));

        Assert.Equal(PipelineErrorCodes.NotFound, exception.Code);
    }

    [Fact]
    public async Task A_concurrent_step_back_is_a_409_with_its_own_code()
    {
        var application = AddApplication();
        await ServiceFor(Actor.Recruiter).ShortlistAsync(application.Id, CancellationToken.None);
        _unitOfWork.Failure = new ConcurrencyConflictException(new InvalidOperationException());

        var exception = await Assert.ThrowsAsync<ConflictException>(() => ServiceFor(Actor.Recruiter).UnshortlistAsync(application.Id, null, CancellationToken.None));

        Assert.Equal(PipelineErrorCodes.ChangedConcurrently, exception.Code);
    }

    [Fact]
    public async Task A_concurrent_change_is_a_409_with_its_own_code()
    {
        var application = AddApplication();
        _unitOfWork.Failure = new ConcurrencyConflictException(new InvalidOperationException());

        var exception = await Assert.ThrowsAsync<ConflictException>(() => ServiceFor(Actor.Recruiter).RejectAsync(application.Id, "Reason", CancellationToken.None));

        Assert.Equal(PipelineErrorCodes.ChangedConcurrently, exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public async Task Rejecting_stores_the_reason()
    {
        var application = AddApplication();

        await ServiceFor(Actor.Recruiter).RejectAsync(application.Id, "Missing experience", CancellationToken.None);

        Assert.Equal(PipelineStage.Rejected, application.Stage);
        Assert.Equal("Missing experience", application.RejectionReason);
    }

    [Theory]
    [InlineData(Actor.Agent)]
    [InlineData(Actor.Auditor)]
    [InlineData(Actor.Candidate)]
    [InlineData(Actor.System)]
    public async Task Rejecting_as_anyone_but_the_recruiter_fails_and_saves_nothing(Actor actor)
    {
        var application = AddApplication();

        var exception = await Assert.ThrowsAsync<FriendlyException>(() => ServiceFor(actor).RejectAsync(application.Id, "Reason", CancellationToken.None));

        Assert.Equal(PipelineErrorCodes.RecruiterOnly, exception.Code);
        Assert.Equal(PipelineStage.New, application.Stage);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_missing_reason_is_required()
    {
        var application = AddApplication();

        var exception = await Assert.ThrowsAsync<FriendlyException>(() => ServiceFor(Actor.Recruiter).RejectAsync(application.Id, null, CancellationToken.None));

        Assert.Equal(PipelineErrorCodes.ReasonRequired, exception.Code);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task An_unknown_application_is_not_found()
    {
        var exception = await Assert.ThrowsAsync<NotFoundException>(() => ServiceFor(Actor.Recruiter).ShortlistAsync(Guid.NewGuid(), CancellationToken.None));

        Assert.Equal(PipelineErrorCodes.NotFound, exception.Code);
    }

    [Fact]
    public async Task A_fairness_audit_application_is_not_part_of_the_pipeline()
    {
        var application = AddApplication(ApplicationPurpose.FairnessAudit);

        var exception = await Assert.ThrowsAsync<NotFoundException>(() => ServiceFor(Actor.Recruiter).RejectAsync(application.Id, "Reason", CancellationToken.None));

        Assert.Equal(PipelineErrorCodes.NotFound, exception.Code);
        Assert.Equal(PipelineStage.New, application.Stage);
    }

    [Fact]
    public async Task Listing_an_unknown_posting_is_not_found()
    {
        var exception = await Assert.ThrowsAsync<NotFoundException>(() => ServiceFor(Actor.Recruiter).ListByPostingAsync(Guid.NewGuid(), null, CancellationToken.None));

        Assert.Equal(JobPostingErrorCodes.NotFound, exception.Code);
    }

    [Fact]
    public async Task Listing_names_the_cv_flags_and_passes_the_stage_filter_on()
    {
        var posting = JobPosting.Create("Backend", "Build the API", _clock);
        _postings.Postings.Add(posting);
        _reader.Items.Add(new PipelineItem(Guid.NewGuid(), "ABCDEFGHJK", "backend-strong-01", PipelineStage.New, _clock.UtcNow, CvFlags.HiddenText | CvFlags.InstructionPattern));
        _reader.Items.Add(new PipelineItem(Guid.NewGuid(), "ABCDEFGHJM", "backend-strong-02", PipelineStage.New, _clock.UtcNow, CvFlags.None));

        var items = await ServiceFor(Actor.Recruiter).ListByPostingAsync(posting.Id, PipelineStage.New, CancellationToken.None);

        Assert.Equal(PipelineStage.New, _reader.RequestedStage);
        Assert.Equal(["HiddenText", "InstructionPattern"], items[0].Flags);
        Assert.Empty(items[1].Flags);
    }

    [Fact]
    public async Task Listing_tells_whether_an_application_has_an_assessment()
    {
        var posting = JobPosting.Create("Backend", "Build the API", _clock);
        _postings.Postings.Add(posting);
        _reader.Items.Add(new PipelineItem(Guid.NewGuid(), "ABCDEFGHJK", "backend-strong-01", PipelineStage.Shortlisted, _clock.UtcNow, CvFlags.None, new AssessmentSummary(Guid.NewGuid(), 80, Recommendation.Shortlist, false)));
        _reader.Items.Add(new PipelineItem(Guid.NewGuid(), "ABCDEFGHJM", "backend-strong-02", PipelineStage.Shortlisted, _clock.UtcNow, CvFlags.None));

        var items = await ServiceFor(Actor.Recruiter).ListByPostingAsync(posting.Id, null, CancellationToken.None);

        Assert.True(items[0].HasAssessment);
        Assert.False(items[1].HasAssessment);
    }

    private PipelineDetail DetailFor(Guid applicationId, Guid postingId) =>
        new(applicationId, postingId, "ABCDEFGHJK", "backend-weak-hidden-white-text", PipelineStage.Assessed, _clock.UtcNow, CvFlags.HiddenText, "text", null);

    [Fact]
    public async Task The_detail_carries_the_latest_assessment_with_its_run_and_the_requirement_texts()
    {
        var posting = JobPosting.Create("Backend", "Build the API", _clock);
        posting.AddRequirement("Five years of C#", RequirementKind.Mandatory, 5);
        _postings.Postings.Add(posting);
        var requirement = posting.Requirements.Single();
        var applicationId = Guid.NewGuid();
        var run = ScreeningRun.Create(posting.Id, ApplicationPurpose.Recruitment, ScreeningMode.Shortlist, 1, [applicationId], 40, 1m, "canary", _clock);
        run.Start(_clock);
        run.RecordAssessment(Assessment.Create(applicationId, 72, Recommendation.Hold, "Partly fits.", [RequirementEvidence.Create(requirement.Id, EvidenceLevel.Partial, "three years of C# at a bank")], true));
        _reader.Detail = DetailFor(applicationId, posting.Id);
        _reader.LatestAssessment = run.Assessments.Single();

        var detail = await ServiceFor(Actor.Recruiter).GetDetailAsync(applicationId, CancellationToken.None);

        var assessment = Assert.IsType<AssessmentDto>(detail.Assessment);
        Assert.Equal(run.Id, assessment.ScreeningRunId);
        Assert.Equal(applicationId, assessment.ApplicationId);
        Assert.Equal("ABCDEFGHJK", assessment.ReferenceNumber);
        Assert.Equal(72, assessment.Score);
        Assert.Equal(Recommendation.Hold, assessment.Recommendation);
        Assert.Equal("Partly fits.", assessment.Rationale);
        Assert.True(assessment.RequiresHumanReview);
        Assert.Equal(["HiddenText"], assessment.Flags);
        var evidence = Assert.Single(assessment.Evidence);
        Assert.Equal("Five years of C#", evidence.RequirementDescription);
        Assert.Equal(RequirementKind.Mandatory, evidence.RequirementKind);
        Assert.Equal(EvidenceLevel.Partial, evidence.Level);
        Assert.Equal("three years of C# at a bank", evidence.CvQuote);
        Assert.True(detail.HasAssessment);
    }

    [Fact]
    public async Task The_detail_of_an_application_without_assessment_has_none()
    {
        var applicationId = Guid.NewGuid();
        _reader.Detail = DetailFor(applicationId, Guid.NewGuid());

        var detail = await ServiceFor(Actor.Recruiter).GetDetailAsync(applicationId, CancellationToken.None);

        Assert.Null(detail.Assessment);
        Assert.False(detail.HasAssessment);
    }

    [Fact]
    public async Task The_detail_of_an_unknown_application_is_not_found()
    {
        var exception = await Assert.ThrowsAsync<NotFoundException>(() => ServiceFor(Actor.Recruiter).GetDetailAsync(Guid.NewGuid(), CancellationToken.None));

        Assert.Equal(PipelineErrorCodes.NotFound, exception.Code);
    }
}
