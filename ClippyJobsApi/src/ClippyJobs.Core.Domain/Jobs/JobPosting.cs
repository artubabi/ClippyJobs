using ClippyJobs.Common.Abstractions;
using ClippyJobs.Common.Abstractions.Exceptions;

namespace ClippyJobs.Core.Domain.Jobs;

public class JobPosting : Entity<Guid>, IAggregateRoot
{
    public const int TitleMaxLength = 200;
    public const int DescriptionMaxLength = 4000;

    private readonly List<JobRequirement> _requirements = [];

    private JobPosting()
        : base(Guid.Empty)
    {
        Title = string.Empty;
        Description = string.Empty;
    }

    private JobPosting(string title, string description, DateTimeOffset createdAt)
        : base(Guid.NewGuid())
    {
        Title = title;
        Description = description;
        Status = JobStatus.Draft;
        CreatedAt = createdAt;
    }

    public string Title { get; private set; }

    public string Description { get; private set; }

    public JobStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public IReadOnlyCollection<JobRequirement> Requirements => [.. _requirements.OrderBy(requirement => requirement.Position)];

    public static JobPosting Create(string title, string description, IClock clock)
    {
        var (validTitle, validDescription) = ValidateTexts(title, description);
        return new JobPosting(validTitle, validDescription, clock.UtcNow);
    }

    public void Edit(string title, string description)
    {
        EnsureNotClosed();
        (Title, Description) = ValidateTexts(title, description);
    }

    public JobRequirement AddRequirement(string description, RequirementKind kind, int weight)
    {
        EnsureNotClosed();

        var errors = new FieldErrors();
        var validDescription = errors.Text("description", description, JobRequirement.DescriptionMaxLength);
        if (weight is < JobRequirement.MinWeight or > JobRequirement.MaxWeight)
        {
            errors.OutOfRange("weight");
        }

        if (!Enum.IsDefined(kind))
        {
            errors.OutOfRange("kind");
        }

        errors.ThrowIfAny();

        var position = _requirements.Count == 0 ? 0 : _requirements.Max(requirement => requirement.Position) + 1;
        var requirement = new JobRequirement(Id, validDescription, kind, weight, position);
        _requirements.Add(requirement);
        return requirement;
    }

    public void RemoveRequirement(Guid requirementId)
    {
        EnsureNotClosed();

        var requirement = _requirements.SingleOrDefault(candidate => candidate.Id == requirementId)
            ?? throw new NotFoundException(JobPostingErrorCodes.RequirementNotFound);

        var remainingMandatory = _requirements.Count(candidate => candidate != requirement && candidate.Kind == RequirementKind.Mandatory);
        if (Status == JobStatus.Published && remainingMandatory == 0)
        {
            throw new FriendlyException(JobPostingErrorCodes.NoMandatoryRequirement);
        }

        _requirements.Remove(requirement);
    }

    public void Publish(IClock clock)
    {
        if (Status != JobStatus.Draft)
        {
            throw new ConflictException(JobPostingErrorCodes.NotDraft);
        }

        if (_requirements.All(requirement => requirement.Kind != RequirementKind.Mandatory))
        {
            throw new FriendlyException(JobPostingErrorCodes.NoMandatoryRequirement);
        }

        Status = JobStatus.Published;
        PublishedAt = clock.UtcNow;
    }

    public void Close(IClock clock)
    {
        if (Status != JobStatus.Published)
        {
            throw new ConflictException(JobPostingErrorCodes.NotPublished);
        }

        Status = JobStatus.Closed;
        ClosedAt = clock.UtcNow;
    }

    private static (string Title, string Description) ValidateTexts(string title, string description)
    {
        var errors = new FieldErrors();
        var validTitle = errors.Text("title", title, TitleMaxLength);
        var validDescription = errors.Text("description", description, DescriptionMaxLength);
        errors.ThrowIfAny();
        return (validTitle, validDescription);
    }

    private void EnsureNotClosed()
    {
        if (Status == JobStatus.Closed)
        {
            throw new ConflictException(JobPostingErrorCodes.Closed);
        }
    }
}
