using ClippyJobs.Core.Application.Candidates;
using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;

namespace ClippyJobs.Core.Application.Tests.Candidates;

public class CvRegistrationServiceTests
{
    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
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

    private sealed class FakeExtractor : ICvTextExtractor
    {
        public CvExtractionResult Result { get; set; } = new("extracted text", CvFlags.None);

        public Exception? Failure { get; set; }

        public int Calls { get; private set; }

        public byte[]? LastPdf { get; private set; }

        public CvExtractionResult Extract(byte[] pdf)
        {
            Calls++;
            LastPdf = pdf;
            return Failure is null ? Result : throw Failure;
        }
    }

    private sealed class FakeSanitizer : ICvSanitizer
    {
        public SanitizationResult Result { get; set; } = new("sanitised text", CvFlags.None);

        public string? LastInput { get; private set; }

        public SanitizationResult Sanitize(string text)
        {
            LastInput = text;
            return Result;
        }
    }

    private sealed class FakeRepository : ICandidateRepository
    {
        public List<Candidate> Candidates { get; } = [];

        public Task<Candidate?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Candidates.SingleOrDefault(candidate => candidate.Id == id));

        public Task AddAsync(Candidate aggregate, CancellationToken cancellationToken)
        {
            Candidates.Add(aggregate);
            return Task.CompletedTask;
        }

        public void Remove(Candidate aggregate) => Candidates.Remove(aggregate);

        public Task<Candidate?> GetByCvNameAsync(CvName cvName, CancellationToken cancellationToken) =>
            Task.FromResult(Candidates.SingleOrDefault(candidate => candidate.CvName == cvName));

        public Task<bool> CvNameExistsAsync(CvName cvName, CancellationToken cancellationToken) =>
            Task.FromResult(Candidates.Any(candidate => candidate.CvName == cvName));

        public Task<IReadOnlyList<string>> ListCvNamesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>([.. Candidates.Select(candidate => candidate.CvName.Value).Order()]);
    }

    private readonly FakeRepository _repository = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeExtractor _extractor = new();
    private readonly FakeSanitizer _sanitizer = new();
    private readonly CvRegistrationService _service;

    public CvRegistrationServiceTests()
    {
        _service = new CvRegistrationService(_repository, _extractor, _sanitizer, _unitOfWork, new FakeClock());
    }

    [Fact]
    public async Task Registers_the_candidate_with_the_original_pdf_and_both_texts()
    {
        byte[] pdf = [1, 2, 3];

        var result = await _service.RegisterAsync("backend-strong-01", pdf, CancellationToken.None);

        var candidate = Assert.Single(_repository.Candidates);
        Assert.Equal(candidate.Id, result.CandidateId);
        Assert.Equal("backend-strong-01", result.CvName);
        Assert.Equal("backend-strong-01", candidate.CvName.Value);
        Assert.Equal(pdf, candidate.CvDocument.OriginalPdf);
        Assert.Equal("extracted text", candidate.CvDocument.ExtractedText);
        Assert.Equal("sanitised text", candidate.CvDocument.SanitizedText);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Sanitises_the_extracted_text()
    {
        _extractor.Result = new CvExtractionResult("visible text of the cv", CvFlags.None);

        await _service.RegisterAsync("a", [1], CancellationToken.None);

        Assert.Equal("visible text of the cv", _sanitizer.LastInput);
    }

    [Fact]
    public async Task Combines_the_flags_of_extraction_and_sanitisation()
    {
        _extractor.Result = new CvExtractionResult("text", CvFlags.HiddenText);
        _sanitizer.Result = new SanitizationResult("clean", CvFlags.InstructionPattern | CvFlags.InvisibleCharacters);

        var result = await _service.RegisterAsync("a", [1], CancellationToken.None);

        Assert.Equal(CvFlags.HiddenText | CvFlags.InstructionPattern | CvFlags.InvisibleCharacters, result.Flags);
        Assert.Equal(result.Flags, _repository.Candidates.Single().CvDocument.Flags);
    }

    [Fact]
    public async Task A_clean_cv_has_no_flags()
    {
        var result = await _service.RegisterAsync("a", [1], CancellationToken.None);

        Assert.Equal(CvFlags.None, result.Flags);
    }

    [Fact]
    public async Task A_taken_name_is_a_conflict_and_nothing_is_processed()
    {
        await _service.RegisterAsync("backend-strong-01", [1], CancellationToken.None);
        var extractorCallsBefore = _extractor.Calls;
        var savesBefore = _unitOfWork.SaveCount;

        var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.RegisterAsync("backend-strong-01", [2], CancellationToken.None));

        Assert.Equal("cv.name_taken", exception.Code);
        Assert.Equal(409, exception.StatusCode);
        Assert.Equal(extractorCallsBefore, _extractor.Calls);
        Assert.Equal(savesBefore, _unitOfWork.SaveCount);
        Assert.Single(_repository.Candidates);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Not Valid")]
    public async Task An_invalid_name_is_a_validation_error_and_nothing_is_processed(string name)
    {
        var exception = await Assert.ThrowsAsync<ValidationFailedException>(() => _service.RegisterAsync(name, [1], CancellationToken.None));

        Assert.True(exception.Errors.ContainsKey("cvName"));
        Assert.Equal(0, _extractor.Calls);
        Assert.Empty(_repository.Candidates);
    }

    [Theory]
    [InlineData(CvErrorCodes.TooLarge)]
    [InlineData(CvErrorCodes.Encrypted)]
    [InlineData(CvErrorCodes.ActiveContent)]
    [InlineData(CvErrorCodes.NoTextLayer)]
    public async Task A_rejected_pdf_stops_the_registration_and_saves_nothing(string code)
    {
        _extractor.Failure = new FriendlyException(code);

        var exception = await Assert.ThrowsAsync<FriendlyException>(() => _service.RegisterAsync("a", [1], CancellationToken.None));

        Assert.Equal(code, exception.Code);
        Assert.Empty(_repository.Candidates);
        Assert.Equal(0, _unitOfWork.SaveCount);
        Assert.Null(_sanitizer.LastInput);
    }

    [Fact]
    public async Task Registered_names_can_be_listed_in_order()
    {
        await _service.RegisterAsync("b-cv", [1], CancellationToken.None);
        await _service.RegisterAsync("a-cv", [1], CancellationToken.None);

        Assert.Equal(["a-cv", "b-cv"], await _repository.ListCvNamesAsync(CancellationToken.None));
    }
}
