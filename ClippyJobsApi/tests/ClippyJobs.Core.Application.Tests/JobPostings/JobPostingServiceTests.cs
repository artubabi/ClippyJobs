using ClippyJobs.Core.Application.JobPostings;
using ClippyJobs.Common.Abstractions;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Jobs;

namespace ClippyJobs.Core.Application.Tests.JobPostings;

public class JobPostingServiceTests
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

    private sealed class FakeRepository : IJobPostingRepository
    {
        public List<JobPosting> Postings { get; } = [];

        public Task<JobPosting?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Postings.SingleOrDefault(posting => posting.Id == id));

        public Task AddAsync(JobPosting aggregate, CancellationToken cancellationToken)
        {
            Postings.Add(aggregate);
            return Task.CompletedTask;
        }

        public void Remove(JobPosting aggregate) => Postings.Remove(aggregate);

        public Task<IReadOnlyList<JobPosting>> ListAsync(JobStatus? status, bool includeRequirements, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<JobPosting>>([.. Postings.Where(posting => status is null || posting.Status == status).OrderByDescending(posting => posting.CreatedAt)]);
    }

    private readonly FakeRepository _repository = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeClock _clock = new();
    private readonly JobPostingService _service;

    public JobPostingServiceTests()
    {
        _service = new JobPostingService(_repository, _unitOfWork, _clock);
    }

    private async Task<JobPostingDto> CreateWithMandatoryRequirementAsync()
    {
        var created = await _service.CreateAsync(new CreateJobPostingRequest("Backend developer", "Build the API."), CancellationToken.None);
        return await _service.AddRequirementAsync(created.Id, new AddRequirementRequest("C# and .NET", RequirementKind.Mandatory, 5), CancellationToken.None);
    }

    [Fact]
    public async Task Create_stores_a_draft_and_saves_once()
    {
        var dto = await _service.CreateAsync(new CreateJobPostingRequest("Backend developer", "Build the API."), CancellationToken.None);

        Assert.Equal("Backend developer", dto.Title);
        Assert.Equal("Build the API.", dto.Description);
        Assert.Equal(JobStatus.Draft, dto.Status);
        Assert.Equal(_clock.UtcNow, dto.CreatedAt);
        Assert.Empty(dto.Requirements);
        Assert.Single(_repository.Postings);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Create_with_missing_fields_reports_required_fields_and_saves_nothing()
    {
        var exception = await Assert.ThrowsAsync<ValidationFailedException>(
            () => _service.CreateAsync(new CreateJobPostingRequest(null, null), CancellationToken.None));

        Assert.Equal(["description", "title"], exception.Errors.Keys.Order());
        Assert.Empty(_repository.Postings);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Get_returns_the_posting_with_its_requirements_in_order()
    {
        var created = await CreateWithMandatoryRequirementAsync();
        await _service.AddRequirementAsync(created.Id, new AddRequirementRequest("SQL", RequirementKind.NiceToHave, 2), CancellationToken.None);

        var dto = await _service.GetAsync(created.Id, CancellationToken.None);

        Assert.Equal(["C# and .NET", "SQL"], dto.Requirements.Select(requirement => requirement.Description));
        Assert.Equal([RequirementKind.Mandatory, RequirementKind.NiceToHave], dto.Requirements.Select(requirement => requirement.Kind));
        Assert.Equal([5, 2], dto.Requirements.Select(requirement => requirement.Weight));
    }

    [Fact]
    public async Task Get_of_an_unknown_posting_is_not_found()
    {
        var exception = await Assert.ThrowsAsync<NotFoundException>(() => _service.GetAsync(Guid.NewGuid(), CancellationToken.None));

        Assert.Equal("job_posting.not_found", exception.Code);
    }

    [Fact]
    public async Task Update_changes_the_texts_and_saves()
    {
        var created = await CreateWithMandatoryRequirementAsync();
        var savesBefore = _unitOfWork.SaveCount;

        var dto = await _service.UpdateAsync(created.Id, new UpdateJobPostingRequest("New title", "New text"), CancellationToken.None);

        Assert.Equal("New title", dto.Title);
        Assert.Equal("New text", dto.Description);
        Assert.Equal(savesBefore + 1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Update_of_an_unknown_posting_is_not_found()
    {
        var exception = await Assert.ThrowsAsync<NotFoundException>(
            () => _service.UpdateAsync(Guid.NewGuid(), new UpdateJobPostingRequest("t", "d"), CancellationToken.None));

        Assert.Equal("job_posting.not_found", exception.Code);
    }

    [Fact]
    public async Task AddRequirement_returns_the_updated_posting()
    {
        var created = await _service.CreateAsync(new CreateJobPostingRequest("Title", "Text"), CancellationToken.None);

        var dto = await _service.AddRequirementAsync(created.Id, new AddRequirementRequest("SQL", RequirementKind.NiceToHave, 3), CancellationToken.None);

        var requirement = Assert.Single(dto.Requirements);
        Assert.Equal("SQL", requirement.Description);
        Assert.Equal(RequirementKind.NiceToHave, requirement.Kind);
        Assert.Equal(3, requirement.Weight);
        Assert.NotEqual(Guid.Empty, requirement.Id);
    }

    [Fact]
    public async Task AddRequirement_without_a_kind_reports_the_kind_as_required_and_saves_nothing()
    {
        var created = await _service.CreateAsync(new CreateJobPostingRequest("Title", "Text"), CancellationToken.None);
        var savesBefore = _unitOfWork.SaveCount;

        var exception = await Assert.ThrowsAsync<ValidationFailedException>(
            () => _service.AddRequirementAsync(created.Id, new AddRequirementRequest("SQL", null, 3), CancellationToken.None));

        Assert.Equal(["required"], exception.Errors["kind"]);
        Assert.Equal(savesBefore, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task AddRequirement_with_invalid_values_reports_field_errors()
    {
        var created = await _service.CreateAsync(new CreateJobPostingRequest("Title", "Text"), CancellationToken.None);

        var exception = await Assert.ThrowsAsync<ValidationFailedException>(
            () => _service.AddRequirementAsync(created.Id, new AddRequirementRequest(null, RequirementKind.Mandatory, 9), CancellationToken.None));

        Assert.Equal(["description", "weight"], exception.Errors.Keys.Order());
    }

    [Fact]
    public async Task RemoveRequirement_returns_the_posting_without_it()
    {
        var created = await CreateWithMandatoryRequirementAsync();
        var extra = await _service.AddRequirementAsync(created.Id, new AddRequirementRequest("SQL", RequirementKind.NiceToHave, 1), CancellationToken.None);

        var dto = await _service.RemoveRequirementAsync(created.Id, extra.Requirements[^1].Id, CancellationToken.None);

        Assert.Equal(["C# and .NET"], dto.Requirements.Select(requirement => requirement.Description));
    }

    [Fact]
    public async Task Publish_without_a_mandatory_requirement_fails_with_422_and_saves_nothing()
    {
        var created = await _service.CreateAsync(new CreateJobPostingRequest("Title", "Text"), CancellationToken.None);
        var savesBefore = _unitOfWork.SaveCount;

        var exception = await Assert.ThrowsAsync<FriendlyException>(() => _service.PublishAsync(created.Id, CancellationToken.None));

        Assert.Equal("job_posting.no_mandatory_requirement", exception.Code);
        Assert.Equal(422, exception.StatusCode);
        Assert.Equal(savesBefore, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Publish_then_close_move_the_posting_through_its_states()
    {
        var created = await CreateWithMandatoryRequirementAsync();
        _clock.UtcNow = _clock.UtcNow.AddHours(1);

        var published = await _service.PublishAsync(created.Id, CancellationToken.None);
        _clock.UtcNow = _clock.UtcNow.AddHours(1);
        var closed = await _service.CloseAsync(created.Id, CancellationToken.None);

        Assert.Equal(JobStatus.Published, published.Status);
        Assert.Equal(created.CreatedAt.AddHours(1), published.PublishedAt);
        Assert.Equal(JobStatus.Closed, closed.Status);
        Assert.Equal(created.CreatedAt.AddHours(2), closed.ClosedAt);
    }

    [Fact]
    public async Task Editing_a_closed_posting_is_a_conflict()
    {
        var created = await CreateWithMandatoryRequirementAsync();
        await _service.PublishAsync(created.Id, CancellationToken.None);
        await _service.CloseAsync(created.Id, CancellationToken.None);

        var exception = await Assert.ThrowsAsync<ConflictException>(
            () => _service.UpdateAsync(created.Id, new UpdateJobPostingRequest("New", "Text"), CancellationToken.None));

        Assert.Equal("job_posting.closed", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public async Task List_returns_summaries_newest_first_and_filters_by_status()
    {
        var first = await CreateWithMandatoryRequirementAsync();
        await _service.PublishAsync(first.Id, CancellationToken.None);
        _clock.UtcNow = _clock.UtcNow.AddMinutes(5);
        await _service.CreateAsync(new CreateJobPostingRequest("Second", "Text"), CancellationToken.None);

        var all = await _service.ListAsync(null, CancellationToken.None);
        var published = await _service.ListAsync(JobStatus.Published, CancellationToken.None);

        Assert.Equal(["Second", "Backend developer"], all.Select(summary => summary.Title));
        Assert.Equal([0, 1], all.Select(summary => summary.RequirementCount));
        var only = Assert.Single(published);
        Assert.Equal(first.Id, only.Id);
        Assert.Equal(JobStatus.Published, only.Status);
        Assert.NotNull(only.PublishedAt);
    }
}
