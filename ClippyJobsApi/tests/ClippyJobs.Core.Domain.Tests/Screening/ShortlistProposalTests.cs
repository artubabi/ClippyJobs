using ClippyJobs.Core.Domain.Exceptions;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Domain.Tests.Screening;

public class ShortlistProposalTests
{
    private static ShortlistProposalItem Item(int rank, string justification = "Because.", Guid? applicationId = null) =>
        ShortlistProposalItem.Create(applicationId ?? Guid.NewGuid(), rank, justification);

    [Fact]
    public void Creates_a_pending_proposal_with_items_ordered_by_rank()
    {
        var proposal = ShortlistProposal.Create([Item(2), Item(1)], "  Summary.  ");

        Assert.Equal("Summary.", proposal.Summary);
        Assert.Equal(ShortlistProposalStatus.PendingReview, proposal.Status);
        Assert.Equal([1, 2], proposal.Items.Select(item => item.Rank));
        Assert.All(proposal.Items, item => Assert.Equal(proposal.Id, item.ShortlistProposalId));
    }

    [Fact]
    public void Reports_every_problem_with_its_field()
    {
        var duplicate = Guid.NewGuid();

        var exception = Assert.Throws<FriendlyException>(() => ShortlistProposal.Create(
            [Item(0, "x", duplicate), Item(1, string.Empty, duplicate), Item(1, new string('x', 1001))],
            " "));

        Assert.Equal(ScreeningErrorCodes.ShortlistProposalInvalid, exception.Code);
        Assert.Equal(422, exception.StatusCode);
        Assert.Equal(["required"], exception.Errors["summary"]);
        Assert.Equal(["out_of_range"], exception.Errors["items[0].rank"]);
        Assert.Equal(["duplicate"], exception.Errors["items[1].applicationId"]);
        Assert.Equal(["required"], exception.Errors["items[1].justification"]);
        Assert.Equal(["duplicate"], exception.Errors["items[2].rank"]);
        Assert.Equal(["too_long"], exception.Errors["items[2].justification"]);
    }

    [Fact]
    public void An_empty_proposal_means_no_candidate_fits()
    {
        var proposal = ShortlistProposal.Create([], "Nobody fits.");

        Assert.Empty(proposal.Items);
        Assert.Equal(ShortlistProposalStatus.PendingReview, proposal.Status);
    }
}
