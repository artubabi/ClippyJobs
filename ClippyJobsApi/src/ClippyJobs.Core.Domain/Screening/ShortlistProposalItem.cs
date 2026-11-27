using ClippyJobs.Core.Domain.Abstractions;

namespace ClippyJobs.Core.Domain.Screening;

public class ShortlistProposalItem : Entity<Guid>
{
    private ShortlistProposalItem()
        : base(Guid.Empty)
    {
        Justification = string.Empty;
    }

    private ShortlistProposalItem(Guid applicationId, int rank, string justification)
        : base(Guid.NewGuid())
    {
        ApplicationId = applicationId;
        Rank = rank;
        Justification = justification;
    }

    public Guid ShortlistProposalId { get; private set; }

    public Guid ApplicationId { get; private set; }

    public int Rank { get; private set; }

    public string Justification { get; private set; }

    public static ShortlistProposalItem Create(Guid applicationId, int rank, string justification) =>
        new(applicationId, rank, justification.Trim());

    internal void AssignTo(Guid proposalId) => ShortlistProposalId = proposalId;
}
