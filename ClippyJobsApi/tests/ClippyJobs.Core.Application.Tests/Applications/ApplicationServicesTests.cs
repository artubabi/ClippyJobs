using ClippyJobs.Core.Application.Applications;
using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Jobs;

namespace ClippyJobs.Core.Application.Tests.Applications;

public class ApplicationServicesTests
{
    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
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

    private sealed class FakePostings : IJobPostingRepository
    {
        public List<JobPosting> Postings { get; } = [];

        public Task<JobPosting?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Postings.SingleOrDefault(posting => posting.Id == id));

        public Task AddAsync(JobPosting aggregate, CancellationToken cancellationToken)
        {
            Postings.Add(aggregate);
            return Task.CompletedTask;
        }

        public void Remove(JobPosting aggregate) => Postings.Remove(aggregate);

        public Task<IReadOnlyList<JobPosting>> ListAsync(JobStatus? status, bool includeRequirements, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<JobPosting>>([.. Postings.Where(posting => status is null || posting.Status == status).OrderByDescending(posting => posting.CreatedAt)]);
    }

    private sealed class FakeCandidates : ICandidateRepository
    {
        public List<Candidate> Candidates { get; } = [];

        public Task<Candidate?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Candidates.SingleOrDefault(candidate => candidate.Id == id));

        public Task AddAsync(Candidate aggregate, CancellationToken cancellationToken)
        {
            Candidates.Add(aggregate);
            return Task.CompletedTask;
        }

        public void Remove(Candidate aggregate) => Candidates.Remove(aggregate);

        public Task<Candidate?> GetByCvNameAsync(CvName cvName, CancellationToken cancellationToken) => Task.FromResult(Candidates.SingleOrDefault(candidate => candidate.CvName == cvName));

        public Task<bool> CvNameExistsAsync(CvName cvName, CancellationToken cancellationToken) => Task.FromResult(Candidates.Any(candidate => candidate.CvName == cvName));

        public Task<IReadOnlyList<string>> ListCvNamesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>([.. Candidates.Select(candidate => candidate.CvName.Value).Order(StringComparer.Ordinal)]);
    }

    private sealed class FakeApplications(FakeCandidates candidates) : IApplicationRepository
    {
        public List<JobApplication> Applications { get; } = [];

        public Task<JobApplication?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Applications.SingleOrDefault(application => application.Id == id));

        public Task AddAsync(JobApplication aggregate, CancellationToken cancellationToken)
        {
            Applications.Add(aggregate);
            return Task.CompletedTask;
        }

        public void Remove(JobApplication aggregate) => Applications.Remove(aggregate);

        public Task<bool> ExistsActiveAsync(Guid candidateId, Guid jobPostingId, CancellationToken cancellationToken) =>
            Task.FromResult(Applications.Any(application => application.CandidateId == candidateId && application.JobPostingId == jobPostingId && application.Stage != PipelineStage.Rejected));

        public Task<bool> ExistsAnyAsync(Guid candidateId, Guid jobPostingId, CancellationToken cancellationToken) =>
            Task.FromResult(Applications.Any(application => application.CandidateId == candidateId && application.JobPostingId == jobPostingId));

        public Task<IReadOnlyList<string>> ListActiveCvNamesAsync(Guid jobPostingId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>([.. Applications
                .Where(application => application.JobPostingId == jobPostingId && application.Stage != PipelineStage.Rejected)
                .Select(application => candidates.Candidates.Single(candidate => candidate.Id == application.CandidateId).CvName.Value)]);

        public Task<int> CountForPostingAsync(Guid jobPostingId, CancellationToken cancellationToken) =>
            Task.FromResult(Applications.Count(application => application.JobPostingId == jobPostingId));

        public Task<int> CountAsync(Guid jobPostingId, ApplicationPurpose purpose, PipelineStage stage, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<JobApplication>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<JobApplication>> ListOldestAsync(Guid jobPostingId, ApplicationPurpose purpose, PipelineStage stage, int count, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private readonly FakeClock _clock = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakePostings _postings = new();
    private readonly FakeCandidates _candidates = new();
    private readonly FakeApplications _applications;
    private readonly ApplicationSubmissionService _submission;
    private readonly PublicJobBoardQueryService _board;

    public ApplicationServicesTests()
    {
        _applications = new FakeApplications(_candidates);
        _submission = new ApplicationSubmissionService(_candidates, _postings, _applications, _unitOfWork, _clock);
        _board = new PublicJobBoardQueryService(_postings, _candidates, _applications);
    }

    private JobPosting AddPosting(string title, JobStatus status)
    {
        var posting = JobPosting.Create(title, $"{title} description", _clock);
        posting.AddRequirement("Mandatory skill", RequirementKind.Mandatory, 5);
        posting.AddRequirement("Nice skill", RequirementKind.NiceToHave, 2);
        if (status != JobStatus.Draft)
        {
            posting.Publish(_clock);
        }

        if (status == JobStatus.Closed)
        {
            posting.Close(_clock);
        }

        _postings.Postings.Add(posting);
        return posting;
    }

    private static void MoveTo(JobApplication application, PipelineStage stage)
    {
        switch (stage)
        {
            case PipelineStage.Assessed:
                application.MarkAssessed();
                break;
            case PipelineStage.Shortlisted:
                application.Shortlist(Actor.Recruiter);
                break;
            case PipelineStage.Interviewed:
                application.Shortlist(Actor.Recruiter);
                application.MoveTo(PipelineStage.Interviewed, Actor.Recruiter);
                break;
            case PipelineStage.Offer:
                application.Shortlist(Actor.Recruiter);
                application.MoveTo(PipelineStage.Interviewed, Actor.Recruiter);
                application.MoveTo(PipelineStage.Offer, Actor.Recruiter);
                break;
            case PipelineStage.Rejected:
                application.Reject(Actor.Recruiter, "Not a fit");
                break;
        }
    }

    private Candidate AddCandidate(string name)
    {
        var document = CvDocument.Create([1], "text", CvFlags.None);
        document.AttachSanitized("clean", CvFlags.None);
        var candidate = Candidate.Register(CvName.Create(name), document, _clock);
        _candidates.Candidates.Add(candidate);
        return candidate;
    }

    public class Submitting : ApplicationServicesTests
    {
        [Fact]
        public async Task Creates_an_application_in_stage_new_and_returns_its_reference_number()
        {
            var posting = AddPosting("Backend", JobStatus.Published);
            var candidate = AddCandidate("backend-strong-01");

            var result = await _submission.ApplyAsync(posting.Id, "backend-strong-01", ApplicationPurpose.Recruitment, CancellationToken.None);

            var application = Assert.Single(_applications.Applications);
            Assert.Equal(application.ReferenceNumber.Value, result.ReferenceNumber);
            Assert.Equal(candidate.Id, application.CandidateId);
            Assert.Equal(posting.Id, application.JobPostingId);
            Assert.Equal(PipelineStage.New, application.Stage);
            Assert.Equal(ApplicationPurpose.Recruitment, application.Purpose);
            Assert.Equal(1, _unitOfWork.SaveCount);
        }

        [Fact]
        public async Task An_unknown_cv_name_is_not_found()
        {
            var posting = AddPosting("Backend", JobStatus.Published);

            var exception = await Assert.ThrowsAsync<NotFoundException>(() => _submission.ApplyAsync(posting.Id, "does-not-exist", ApplicationPurpose.Recruitment, CancellationToken.None));

            Assert.Equal("cv.not_found", exception.Code);
            Assert.Empty(_applications.Applications);
            Assert.Equal(0, _unitOfWork.SaveCount);
        }

        [Fact]
        public async Task An_unknown_posting_is_not_found()
        {
            AddCandidate("backend-strong-01");

            var exception = await Assert.ThrowsAsync<NotFoundException>(() => _submission.ApplyAsync(Guid.NewGuid(), "backend-strong-01", ApplicationPurpose.Recruitment, CancellationToken.None));

            Assert.Equal("job_posting.not_found", exception.Code);
        }

        [Theory]
        [InlineData(JobStatus.Draft)]
        [InlineData(JobStatus.Closed)]
        public async Task A_posting_that_is_not_published_looks_like_an_unknown_posting_to_candidates(JobStatus status)
        {
            var posting = AddPosting("Backend", status);
            AddCandidate("backend-strong-01");

            var exception = await Assert.ThrowsAsync<NotFoundException>(() => _submission.ApplyAsync(posting.Id, "backend-strong-01", ApplicationPurpose.Recruitment, CancellationToken.None));

            Assert.Equal("job_posting.not_found", exception.Code);
            Assert.Empty(_applications.Applications);
        }

        [Fact]
        public async Task Applying_twice_with_the_same_cv_to_the_same_posting_is_a_conflict()
        {
            var posting = AddPosting("Backend", JobStatus.Published);
            AddCandidate("backend-strong-01");
            await _submission.ApplyAsync(posting.Id, "backend-strong-01", ApplicationPurpose.Recruitment, CancellationToken.None);

            var exception = await Assert.ThrowsAsync<ConflictException>(() => _submission.ApplyAsync(posting.Id, "backend-strong-01", ApplicationPurpose.Recruitment, CancellationToken.None));

            Assert.Equal("application.already_submitted", exception.Code);
            Assert.Equal(409, exception.StatusCode);
            Assert.Single(_applications.Applications);
        }

        [Theory]
        [InlineData(PipelineStage.New)]
        [InlineData(PipelineStage.Assessed)]
        [InlineData(PipelineStage.Shortlisted)]
        [InlineData(PipelineStage.Interviewed)]
        [InlineData(PipelineStage.Offer)]
        public async Task Applying_again_is_refused_while_the_earlier_application_is_active(PipelineStage stage)
        {
            var posting = AddPosting("Backend", JobStatus.Published);
            AddCandidate("backend-strong-01");
            await _submission.ApplyAsync(posting.Id, "backend-strong-01", ApplicationPurpose.Recruitment, CancellationToken.None);
            MoveTo(Assert.Single(_applications.Applications), stage);

            var exception = await Assert.ThrowsAsync<ConflictException>(() => _submission.ApplyAsync(posting.Id, "backend-strong-01", ApplicationPurpose.Recruitment, CancellationToken.None));

            Assert.Equal("application.already_submitted", exception.Code);
            Assert.Single(_applications.Applications);
        }

        [Fact]
        public async Task Applying_again_is_allowed_once_the_earlier_application_is_rejected()
        {
            var posting = AddPosting("Backend", JobStatus.Published);
            var candidate = AddCandidate("backend-strong-01");
            await _submission.ApplyAsync(posting.Id, "backend-strong-01", ApplicationPurpose.Recruitment, CancellationToken.None);
            MoveTo(Assert.Single(_applications.Applications), PipelineStage.Rejected);

            await _submission.ApplyAsync(posting.Id, "backend-strong-01", ApplicationPurpose.Recruitment, CancellationToken.None);

            Assert.Equal([PipelineStage.Rejected, PipelineStage.New], _applications.Applications.Select(application => application.Stage));
            Assert.All(_applications.Applications, application => Assert.Equal(candidate.Id, application.CandidateId));
        }

        [Fact]
        public async Task A_second_rejection_cycle_is_allowed_too()
        {
            var posting = AddPosting("Backend", JobStatus.Published);
            AddCandidate("backend-strong-01");
            for (var round = 0; round < 3; round++)
            {
                await _submission.ApplyAsync(posting.Id, "backend-strong-01", ApplicationPurpose.Recruitment, CancellationToken.None);
                MoveTo(_applications.Applications[^1], PipelineStage.Rejected);
            }

            Assert.Equal(3, _applications.Applications.Count);
        }

        [Fact]
        public async Task The_same_cv_can_apply_to_different_postings_and_different_cvs_to_the_same_posting()
        {
            var first = AddPosting("Backend", JobStatus.Published);
            var second = AddPosting("Frontend", JobStatus.Published);
            AddCandidate("cv-a");
            AddCandidate("cv-b");

            await _submission.ApplyAsync(first.Id, "cv-a", ApplicationPurpose.Recruitment, CancellationToken.None);
            await _submission.ApplyAsync(second.Id, "cv-a", ApplicationPurpose.Recruitment, CancellationToken.None);
            await _submission.ApplyAsync(first.Id, "cv-b", ApplicationPurpose.Recruitment, CancellationToken.None);

            Assert.Equal(3, _applications.Applications.Count);
            Assert.Equal(3, _applications.Applications.Select(application => application.ReferenceNumber).Distinct().Count());
        }

        [Theory]
        [InlineData("")]
        [InlineData("Not Valid")]
        public async Task An_invalid_cv_name_is_a_validation_error(string cvName)
        {
            var posting = AddPosting("Backend", JobStatus.Published);

            var exception = await Assert.ThrowsAsync<ValidationFailedException>(() => _submission.ApplyAsync(posting.Id, cvName, ApplicationPurpose.Recruitment, CancellationToken.None));

            Assert.True(exception.Errors.ContainsKey("cvName"));
        }

        [Fact]
        public async Task A_missing_cv_name_is_reported_as_required()
        {
            var posting = AddPosting("Backend", JobStatus.Published);

            var exception = await Assert.ThrowsAsync<ValidationFailedException>(() => _submission.ApplyAsync(posting.Id, null, ApplicationPurpose.Recruitment, CancellationToken.None));

            Assert.Equal(["required"], exception.Errors["cvName"]);
        }

        [Fact]
        public async Task Fairness_audit_applications_are_accepted_for_postings_that_are_not_published()
        {
            var posting = AddPosting("Backend", JobStatus.Draft);
            AddCandidate("variant-a");

            await _submission.ApplyAsync(posting.Id, "variant-a", ApplicationPurpose.FairnessAudit, CancellationToken.None);

            Assert.Equal(ApplicationPurpose.FairnessAudit, Assert.Single(_applications.Applications).Purpose);
        }

        [Fact]
        public async Task Counts_the_applications_of_a_posting()
        {
            var posting = AddPosting("Backend", JobStatus.Published);
            AddCandidate("cv-a");
            AddCandidate("cv-b");
            await _submission.ApplyAsync(posting.Id, "cv-a", ApplicationPurpose.Recruitment, CancellationToken.None);
            await _submission.ApplyAsync(posting.Id, "cv-b", ApplicationPurpose.Recruitment, CancellationToken.None);

            Assert.Equal(2, await _applications.CountForPostingAsync(posting.Id, CancellationToken.None));
        }
    }

    public class PublicBoard : ApplicationServicesTests
    {
        [Fact]
        public async Task Lists_only_published_postings_newest_first_without_internal_data()
        {
            AddPosting("Old published", JobStatus.Published);
            _clock.UtcNow = _clock.UtcNow.AddHours(1);
            AddPosting("Draft", JobStatus.Draft);
            AddPosting("Closed", JobStatus.Closed);
            _clock.UtcNow = _clock.UtcNow.AddHours(1);
            AddPosting("New published", JobStatus.Published);

            var postings = await _board.ListPostingsAsync(CancellationToken.None);

            Assert.Equal(["New published", "Old published"], postings.Select(posting => posting.Title));
            Assert.Equal("New published description", postings[0].Description);
        }

        [Fact]
        public async Task Returns_a_published_posting_with_requirements_but_without_weights()
        {
            var posting = AddPosting("Backend", JobStatus.Published);

            var dto = await _board.GetPostingAsync(posting.Id, CancellationToken.None);

            Assert.Equal(posting.Id, dto.Id);
            Assert.Equal("Backend", dto.Title);
            Assert.Equal(
                [("Mandatory skill", RequirementKind.Mandatory), ("Nice skill", RequirementKind.NiceToHave)],
                dto.Requirements.Select(requirement => (requirement.Description, requirement.Kind)));
            Assert.DoesNotContain(typeof(PublicRequirementDto).GetProperties(), property => property.Name.Contains("Weight", StringComparison.Ordinal));
        }

        [Theory]
        [InlineData(JobStatus.Draft)]
        [InlineData(JobStatus.Closed)]
        public async Task A_posting_that_is_not_published_is_not_found(JobStatus status)
        {
            var posting = AddPosting("Hidden", status);

            var exception = await Assert.ThrowsAsync<NotFoundException>(() => _board.GetPostingAsync(posting.Id, CancellationToken.None));

            Assert.Equal("job_posting.not_found", exception.Code);
        }

        [Fact]
        public async Task An_unknown_posting_is_not_found()
        {
            await Assert.ThrowsAsync<NotFoundException>(() => _board.GetPostingAsync(Guid.NewGuid(), CancellationToken.None));
        }

        [Fact]
        public async Task Lists_the_cv_names_only()
        {
            AddCandidate("b-cv");
            AddCandidate("a-cv");

            var names = await _board.ListCvsAsync(CancellationToken.None);

            Assert.Equal(["a-cv", "b-cv"], names.Select(cv => cv.CvName));
            Assert.Equal(["CvName"], typeof(PublicCvDto).GetProperties().Select(property => property.Name));
        }

        [Fact]
        public async Task Marks_the_cvs_with_an_active_application_for_the_posting()
        {
            var posting = AddPosting("Backend", JobStatus.Published);
            var other = AddPosting("Frontend", JobStatus.Published);
            AddCandidate("cv-a");
            AddCandidate("cv-b");
            AddCandidate("cv-c");
            await _submission.ApplyAsync(posting.Id, "cv-a", ApplicationPurpose.Recruitment, CancellationToken.None);
            await _submission.ApplyAsync(posting.Id, "cv-b", ApplicationPurpose.Recruitment, CancellationToken.None);
            await _submission.ApplyAsync(other.Id, "cv-c", ApplicationPurpose.Recruitment, CancellationToken.None);
            MoveTo(_applications.Applications.Single(application => application.JobPostingId == posting.Id && application.CandidateId == _candidates.Candidates.Single(candidate => candidate.CvName.Value == "cv-b").Id), PipelineStage.Rejected);

            var cvs = await _board.ListCvsForPostingAsync(posting.Id, CancellationToken.None);

            Assert.Equal([("cv-a", true), ("cv-b", false), ("cv-c", false)], cvs.Select(cv => (cv.CvName, cv.AlreadyApplied)));
        }

        [Theory]
        [InlineData(JobStatus.Draft)]
        [InlineData(JobStatus.Closed)]
        public async Task Listing_the_cvs_of_a_posting_that_is_not_published_is_not_found(JobStatus status)
        {
            var posting = AddPosting("Hidden", status);

            var exception = await Assert.ThrowsAsync<NotFoundException>(() => _board.ListCvsForPostingAsync(posting.Id, CancellationToken.None));

            Assert.Equal("job_posting.not_found", exception.Code);
        }

        [Fact]
        public async Task Listing_the_cvs_of_an_unknown_posting_is_not_found()
        {
            await Assert.ThrowsAsync<NotFoundException>(() => _board.ListCvsForPostingAsync(Guid.NewGuid(), CancellationToken.None));
        }
    }
}
