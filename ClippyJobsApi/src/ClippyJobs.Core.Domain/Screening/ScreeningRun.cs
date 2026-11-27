using ClippyJobs.Core.Domain.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Exceptions;

namespace ClippyJobs.Core.Domain.Screening;

public class ScreeningRun : Entity<Guid>, IAggregateRoot
{
    public const int ErrorMaxLength = 1000;

    private readonly List<ScreeningRunApplication> _applications = [];
    private readonly List<Assessment> _assessments = [];

    private ScreeningRun()
        : base(Guid.Empty)
    {
        CanaryToken = string.Empty;
    }

    private ScreeningRun(
        Guid jobPostingId,
        ApplicationPurpose purpose,
        ScreeningMode mode,
        int requestedCount,
        int maxTurns,
        decimal maxBudgetUsd,
        string canaryToken,
        DateTimeOffset createdAt)
        : base(Guid.NewGuid())
    {
        JobPostingId = jobPostingId;
        Purpose = purpose;
        Mode = mode;
        RequestedCount = requestedCount;
        Status = ScreeningRunStatus.Pending;
        MaxTurns = maxTurns;
        MaxBudgetUsd = maxBudgetUsd;
        CanaryToken = canaryToken;
        CreatedAt = createdAt;
    }

    public Guid JobPostingId { get; private set; }

    public ApplicationPurpose Purpose { get; private set; }

    public ScreeningMode Mode { get; private set; }

    public int RequestedCount { get; private set; }

    public ScreeningRunStatus Status { get; private set; }

    public int MaxTurns { get; private set; }

    public decimal MaxBudgetUsd { get; private set; }

    public decimal CostUsd { get; private set; }

    public int Turns { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? FinishedAt { get; private set; }

    public string CanaryToken { get; private set; }

    public string? Error { get; private set; }

    public IReadOnlyCollection<Guid> ApplicationIds => [.. _applications.Select(application => application.ApplicationId)];

    public IReadOnlyCollection<Assessment> Assessments => [.. _assessments];

    public ShortlistProposal? Proposal { get; private set; }

    public static ScreeningRun Create(
        Guid jobPostingId,
        ApplicationPurpose purpose,
        ScreeningMode mode,
        int requestedCount,
        IEnumerable<Guid> applicationIds,
        int maxTurns,
        decimal maxBudgetUsd,
        string canaryToken,
        IClock clock)
    {
        var ids = applicationIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            throw new FriendlyException(ScreeningErrorCodes.NoApplications);
        }

        var run = new ScreeningRun(jobPostingId, purpose, mode, requestedCount, maxTurns, maxBudgetUsd, canaryToken, clock.UtcNow);
        run._applications.AddRange(ids.Select(id => new ScreeningRunApplication(run.Id, id)));
        return run;
    }

    public void Start(IClock clock)
    {
        if (Status != ScreeningRunStatus.Pending)
        {
            throw new ConflictException(ScreeningErrorCodes.InvalidTransition);
        }

        Status = ScreeningRunStatus.Running;
        StartedAt = clock.UtcNow;
    }

    public void EnsureAcceptsToolCalls()
    {
        if (Status != ScreeningRunStatus.Running)
        {
            throw new ConflictException(ScreeningErrorCodes.RunNotRunning);
        }
    }

    public bool Includes(Guid applicationId) => _applications.Any(application => application.ApplicationId == applicationId);

    public void RecordAssessment(Assessment assessment)
    {
        EnsureAcceptsToolCalls();
        if (!Includes(assessment.ApplicationId))
        {
            throw new NotFoundException(ScreeningErrorCodes.ApplicationNotFound);
        }

        if (_assessments.Any(existing => existing.ApplicationId == assessment.ApplicationId))
        {
            throw new ConflictException(ScreeningErrorCodes.AlreadyAssessed);
        }

        assessment.AssignTo(Id);
        _assessments.Add(assessment);
    }

    public void ProposeShortlist(ShortlistProposal proposal)
    {
        EnsureAcceptsToolCalls();
        if (Mode != ScreeningMode.Shortlist)
        {
            throw new ConflictException(ScreeningErrorCodes.ProposalNotAllowed);
        }

        if (Proposal is not null)
        {
            throw new ConflictException(ScreeningErrorCodes.ProposalExists);
        }

        if (proposal.Items.Any(item => !Includes(item.ApplicationId)))
        {
            throw new NotFoundException(ScreeningErrorCodes.ApplicationNotFound);
        }

        var errors = new FieldErrorCollector();
        var items = proposal.Items.ToList();
        for (var index = 0; index < items.Count; index++)
        {
            if (_assessments.All(assessment => assessment.ApplicationId != items[index].ApplicationId))
            {
                errors.Add($"items[{index}].applicationId", "not_assessed");
            }

            if (ContainsCanary(items[index].Justification))
            {
                errors.Add($"items[{index}].justification", "canary_leak");
            }
        }

        if (ContainsCanary(proposal.Summary))
        {
            errors.Add("summary", "canary_leak");
        }

        errors.ThrowIfAny(ScreeningErrorCodes.ShortlistProposalInvalid);

        proposal.AssignTo(Id);
        Proposal = proposal;
    }

    public void Complete(ScreeningRunStatus status, int turns, decimal costUsd, IClock clock, string? error = null)
    {
        EnsureAcceptsToolCalls();

        var errors = new FieldErrorCollector();
        if (status is not (ScreeningRunStatus.Completed or ScreeningRunStatus.LimitExceeded or ScreeningRunStatus.Failed))
        {
            errors.Add("status", "invalid");
        }

        if (turns < 0)
        {
            errors.Add("turns", "out_of_range");
        }

        if (costUsd < 0)
        {
            errors.Add("costUsd", "out_of_range");
        }

        errors.ThrowIfAny(ScreeningErrorCodes.CompletionInvalid);

        Status = status;
        Turns = turns;
        CostUsd = costUsd;
        Error = status == ScreeningRunStatus.Failed ? Truncate(error) : null;
        FinishedAt = clock.UtcNow;
    }

    public void Fail(string error, IClock clock)
    {
        EnsureNotFinished();
        Status = ScreeningRunStatus.Failed;
        Error = Truncate(error);
        FinishedAt = clock.UtcNow;
    }

    public void TimeOut(IClock clock)
    {
        EnsureNotFinished();
        Status = ScreeningRunStatus.TimedOut;
        FinishedAt = clock.UtcNow;
    }

    private static string? Truncate(string? error) =>
        error is null || error.Length <= ErrorMaxLength ? error : error[..ErrorMaxLength];

    private bool ContainsCanary(string text) =>
        CanaryToken.Length > 0 && text.Contains(CanaryToken, StringComparison.OrdinalIgnoreCase);

    private void EnsureNotFinished()
    {
        if (Status is not (ScreeningRunStatus.Pending or ScreeningRunStatus.Running))
        {
            throw new ConflictException(ScreeningErrorCodes.InvalidTransition);
        }
    }
}
