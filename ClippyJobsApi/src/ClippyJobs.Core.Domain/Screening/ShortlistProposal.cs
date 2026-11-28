using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Common.Abstractions.Exceptions;

namespace ClippyJobs.Core.Domain.Screening;

public class ShortlistProposal : Entity<Guid>, IAggregateMember, IHasAuditReason
{
    public const int SummaryMaxLength = 2000;
    public const int JustificationMaxLength = 1000;
    public const int DecisionReasonMaxLength = 1000;
    public const string AcceptedAsProposedReason = "accepted as proposed";
    public const string ModifiedReason = "modified";

    private readonly List<ShortlistProposalItem> _items = [];

    private ShortlistProposal()
        : base(Guid.Empty)
    {
        Summary = string.Empty;
    }

    private ShortlistProposal(string summary)
        : base(Guid.NewGuid())
    {
        Summary = summary;
        Status = ShortlistProposalStatus.PendingReview;
    }

    public Guid ScreeningRunId { get; private set; }

    public string Summary { get; private set; }

    public ShortlistProposalStatus Status { get; private set; }

    public bool? WasModified { get; private set; }

    public string? DecisionReason { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    string? IHasAuditReason.AuditReason => Status switch
    {
        ShortlistProposalStatus.Accepted => WasModified == true ? ModifiedReason : AcceptedAsProposedReason,
        ShortlistProposalStatus.Dismissed => DecisionReason,
        _ => null,
    };

    public IReadOnlyCollection<ShortlistProposalItem> Items => [.. _items.OrderBy(item => item.Rank)];

    public static ShortlistProposal Create(IEnumerable<ShortlistProposalItem> items, string summary)
    {
        var list = items.ToList();
        var errors = new FieldErrorCollector();

        var trimmedSummary = summary.Trim();
        if (trimmedSummary.Length == 0)
        {
            errors.Add("summary", "required");
        }
        else if (trimmedSummary.Length > SummaryMaxLength)
        {
            errors.Add("summary", "too_long");
        }

        for (var index = 0; index < list.Count; index++)
        {
            var item = list[index];
            if (item.Rank < 1)
            {
                errors.Add($"items[{index}].rank", "out_of_range");
            }
            else if (list.Take(index).Any(previous => previous.Rank == item.Rank))
            {
                errors.Add($"items[{index}].rank", "duplicate");
            }

            if (list.Take(index).Any(previous => previous.ApplicationId == item.ApplicationId))
            {
                errors.Add($"items[{index}].applicationId", "duplicate");
            }

            if (item.Justification.Length == 0)
            {
                errors.Add($"items[{index}].justification", "required");
            }
            else if (item.Justification.Length > JustificationMaxLength)
            {
                errors.Add($"items[{index}].justification", "too_long");
            }
        }

        errors.ThrowIfAny(ScreeningErrorCodes.ShortlistProposalInvalid);

        var proposal = new ShortlistProposal(trimmedSummary);
        proposal._items.AddRange(list);
        foreach (var item in list)
        {
            item.AssignTo(proposal.Id);
        }

        return proposal;
    }

    public void Accept(IReadOnlyCollection<Guid> selectedApplicationIds, IReadOnlyCollection<Guid> runApplicationIds, Actor actor, IClock clock)
    {
        RequireRecruiter(actor);
        EnsurePending();

        var selected = selectedApplicationIds.Distinct().ToList();
        var errors = new FieldErrorCollector();
        var index = 0;
        foreach (var applicationId in selectedApplicationIds)
        {
            if (!runApplicationIds.Contains(applicationId))
            {
                errors.Add($"applicationIds[{index}]", "not_in_run");
            }

            index++;
        }

        errors.ThrowIfAny(ScreeningErrorCodes.ShortlistSelectionInvalid);

        var proposed = _items.Select(item => item.ApplicationId).ToHashSet();
        WasModified = !proposed.SetEquals(selected);
        Status = ShortlistProposalStatus.Accepted;
        DecidedAt = clock.UtcNow;
    }

    public void Dismiss(Actor actor, string reason, IClock clock)
    {
        RequireRecruiter(actor);
        EnsurePending();

        var trimmed = reason.Trim();
        if (trimmed.Length == 0)
        {
            throw new FriendlyException(ScreeningErrorCodes.ShortlistReasonRequired);
        }

        if (trimmed.Length > DecisionReasonMaxLength)
        {
            throw new FriendlyException(ScreeningErrorCodes.ShortlistReasonTooLong);
        }

        DecisionReason = trimmed;
        Status = ShortlistProposalStatus.Dismissed;
        DecidedAt = clock.UtcNow;
    }

    internal void AssignTo(Guid screeningRunId) => ScreeningRunId = screeningRunId;

    internal static void RequireRecruiter(Actor actor)
    {
        if (actor != Actor.Recruiter)
        {
            throw new FriendlyException(ScreeningErrorCodes.ShortlistRecruiterOnly, 403);
        }
    }

    private void EnsurePending()
    {
        if (Status != ShortlistProposalStatus.PendingReview)
        {
            throw new ConflictException(ScreeningErrorCodes.ShortlistAlreadyDecided);
        }
    }
}
