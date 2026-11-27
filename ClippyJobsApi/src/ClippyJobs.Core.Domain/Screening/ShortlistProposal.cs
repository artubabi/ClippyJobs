using ClippyJobs.Core.Domain.Abstractions;
using ClippyJobs.Core.Domain.Exceptions;

namespace ClippyJobs.Core.Domain.Screening;

public class ShortlistProposal : Entity<Guid>, IAggregateMember
{
    public const int SummaryMaxLength = 2000;
    public const int JustificationMaxLength = 1000;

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

        if (list.Count == 0)
        {
            errors.Add("items", "required");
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

    internal void AssignTo(Guid screeningRunId) => ScreeningRunId = screeningRunId;
}
