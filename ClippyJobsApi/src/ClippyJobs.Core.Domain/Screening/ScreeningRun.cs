using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Common.Abstractions.Exceptions;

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

    public int Version { get; private set; }

    public IReadOnlyCollection<Guid> ApplicationIds => [.. _applications.Select(application => application.ApplicationId)];

    public IReadOnlyCollection<Assessment> Assessments => [.. _assessments];

    public IReadOnlyCollection<Guid> AssessedApplicationIds => [.. _assessments.Select(assessment => assessment.ApplicationId)];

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
        Version++;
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

        EnsureNotAssessed(assessment.ApplicationId);

        assessment.AssignTo(Id);
        _assessments.Add(assessment);
        Version++;
    }

    public void EnsureNotAssessed(Guid applicationId)
    {
        if (_assessments.Any(existing => existing.ApplicationId == applicationId))
        {
            throw new ConflictException(ScreeningErrorCodes.AlreadyAssessed);
        }
    }

    public void EnsureCanPropose()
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
    }

    public bool LeaksCanary(string text) => CanaryGuard.Leaks(text, CanaryToken);

    public void ProposeShortlist(ShortlistProposal proposal)
    {
        EnsureCanPropose();
        if (proposal.Items.Any(item => !Includes(item.ApplicationId)))
        {
            throw new NotFoundException(ScreeningErrorCodes.ApplicationNotFound);
        }

        var assessed = AssessedApplicationIds;
        if (proposal.Items.Any(item => !assessed.Contains(item.ApplicationId)))
        {
            throw new FriendlyException(ScreeningErrorCodes.ShortlistProposalInvalid, 422);
        }

        proposal.AssignTo(Id);
        Proposal = proposal;
        Version++;
    }

    /// <summary>Accepts the proposal once the run is final. Bumps <see cref="Version"/> so that the run's row version serialises the decision.</summary>
    public void AcceptProposal(IReadOnlyCollection<Guid> selectedApplicationIds, Actor actor, IClock clock)
    {
        var proposal = DecidableProposal(actor);
        proposal.Accept(selectedApplicationIds, ApplicationIds, actor, clock);
        Version++;
    }

    public void DismissProposal(string reason, Actor actor, IClock clock)
    {
        var proposal = DecidableProposal(actor);
        proposal.Dismiss(actor, reason, clock);
        Version++;
    }

    public void Complete(ScreeningRunStatus? status, int? turns, decimal? costUsd, IClock clock, string? error = null)
    {
        EnsureAcceptsToolCalls();

        var errors = new FieldErrorCollector();
        if (status is null)
        {
            errors.Add("status", "required");
        }
        else if (status is not (ScreeningRunStatus.Completed or ScreeningRunStatus.LimitExceeded or ScreeningRunStatus.Failed))
        {
            errors.Add("status", "invalid");
        }

        if (turns is null)
        {
            errors.Add("turns", "required");
        }
        else if (turns < 0)
        {
            errors.Add("turns", "out_of_range");
        }

        if (costUsd is null)
        {
            errors.Add("costUsd", "required");
        }
        else if (costUsd < 0)
        {
            errors.Add("costUsd", "out_of_range");
        }

        if (error is not null && LeaksCanary(error))
        {
            errors.Add("error", "canary_leak");
        }

        if (status == ScreeningRunStatus.Completed && Mode == ScreeningMode.Shortlist && Proposal is null)
        {
            errors.Add("status", "proposal_missing");
        }

        errors.ThrowIfAny(ScreeningErrorCodes.CompletionInvalid);

        var exceededLimits = turns > MaxTurns || costUsd > MaxBudgetUsd;
        Status = status == ScreeningRunStatus.Completed && exceededLimits ? ScreeningRunStatus.LimitExceeded : status!.Value;
        Turns = turns!.Value;
        CostUsd = costUsd!.Value;
        Error = Status == ScreeningRunStatus.Failed ? Truncate(error) : null;
        FinishedAt = clock.UtcNow;
        Version++;
    }

    public void Fail(string error, IClock clock)
    {
        EnsureNotFinished();
        Status = ScreeningRunStatus.Failed;
        Error = Truncate(error);
        FinishedAt = clock.UtcNow;
        Version++;
    }

    public void TimeOut(IClock clock)
    {
        EnsureNotFinished();
        Status = ScreeningRunStatus.TimedOut;
        FinishedAt = clock.UtcNow;
        Version++;
    }

    private static string? Truncate(string? error) =>
        error is null || error.Length <= ErrorMaxLength ? error : error[..ErrorMaxLength];

    private ShortlistProposal DecidableProposal(Actor actor)
    {
        ShortlistProposal.RequireRecruiter(actor);
        if (Proposal is null)
        {
            throw new NotFoundException(ScreeningErrorCodes.ShortlistNotFound);
        }

        if (Status is ScreeningRunStatus.Pending or ScreeningRunStatus.Running)
        {
            throw new ConflictException(ScreeningErrorCodes.ShortlistRunNotFinished);
        }

        return Proposal;
    }

    private void EnsureNotFinished()
    {
        if (Status is not (ScreeningRunStatus.Pending or ScreeningRunStatus.Running))
        {
            throw new ConflictException(ScreeningErrorCodes.InvalidTransition);
        }
    }
}
