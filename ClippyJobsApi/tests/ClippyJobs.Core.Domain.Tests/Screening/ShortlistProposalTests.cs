using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Domain.Tests.Screening;

public class ShortlistProposalTests
{
    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);
    }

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

    private static (ShortlistProposal Proposal, Guid[] Proposed, Guid[] RunApplications) ProposalOfTwoInRunOfThree()
    {
        Guid[] runApplications = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        var proposal = ShortlistProposal.Create([Item(1, applicationId: runApplications[0]), Item(2, applicationId: runApplications[1])], "Summary.");
        return (proposal, runApplications[..2], runApplications);
    }

    [Fact]
    public void Accepting_the_proposal_as_it_is_records_that_it_was_not_modified()
    {
        var (proposal, proposed, runApplications) = ProposalOfTwoInRunOfThree();

        proposal.Accept([proposed[1], proposed[0]], runApplications, Actor.Recruiter, new FakeClock());

        Assert.Equal(ShortlistProposalStatus.Accepted, proposal.Status);
        Assert.False(proposal.WasModified);
        Assert.Equal(new FakeClock().UtcNow, proposal.DecidedAt);
        Assert.Equal(ShortlistProposal.AcceptedAsProposedReason, ((IHasAuditReason)proposal).AuditReason);
    }

    [Fact]
    public void Accepting_a_different_selection_within_the_run_records_the_modification()
    {
        var (proposal, proposed, runApplications) = ProposalOfTwoInRunOfThree();

        proposal.Accept([proposed[0], runApplications[2]], runApplications, Actor.Recruiter, new FakeClock());

        Assert.Equal(ShortlistProposalStatus.Accepted, proposal.Status);
        Assert.True(proposal.WasModified);
        Assert.Equal(ShortlistProposal.ModifiedReason, ((IHasAuditReason)proposal).AuditReason);
    }

    [Fact]
    public void A_selection_may_be_smaller_than_the_proposal_or_empty()
    {
        var (smaller, proposed, runApplications) = ProposalOfTwoInRunOfThree();
        var (empty, _, emptyRunApplications) = ProposalOfTwoInRunOfThree();

        smaller.Accept([proposed[0]], runApplications, Actor.Recruiter, new FakeClock());
        empty.Accept([], emptyRunApplications, Actor.Recruiter, new FakeClock());

        Assert.True(smaller.WasModified);
        Assert.True(empty.WasModified);
    }

    [Fact]
    public void Duplicate_ids_in_the_selection_count_once()
    {
        var (proposal, proposed, runApplications) = ProposalOfTwoInRunOfThree();

        proposal.Accept([proposed[0], proposed[1], proposed[1]], runApplications, Actor.Recruiter, new FakeClock());

        Assert.False(proposal.WasModified);
    }

    [Fact]
    public void A_selection_outside_the_run_is_rejected_and_the_proposal_stays_pending()
    {
        var (proposal, proposed, runApplications) = ProposalOfTwoInRunOfThree();

        var exception = Assert.Throws<FriendlyException>(() =>
            proposal.Accept([proposed[0], Guid.NewGuid()], runApplications, Actor.Recruiter, new FakeClock()));

        Assert.Equal(ScreeningErrorCodes.ShortlistSelectionInvalid, exception.Code);
        Assert.Equal(422, exception.StatusCode);
        Assert.Equal(["not_in_run"], exception.Errors["applicationIds[1]"]);
        Assert.Equal(ShortlistProposalStatus.PendingReview, proposal.Status);
        Assert.Null(proposal.WasModified);
    }

    [Theory]
    [InlineData(Actor.Agent)]
    [InlineData(Actor.Auditor)]
    [InlineData(Actor.Candidate)]
    [InlineData(Actor.System)]
    public void Only_a_recruiter_can_decide(Actor actor)
    {
        var (accepted, proposed, runApplications) = ProposalOfTwoInRunOfThree();
        var (dismissed, _, _) = ProposalOfTwoInRunOfThree();

        var accept = Assert.Throws<FriendlyException>(() => accepted.Accept(proposed, runApplications, actor, new FakeClock()));
        var dismiss = Assert.Throws<FriendlyException>(() => dismissed.Dismiss(actor, "No.", new FakeClock()));

        Assert.All([accept, dismiss], exception =>
        {
            Assert.Equal(ScreeningErrorCodes.ShortlistRecruiterOnly, exception.Code);
            Assert.Equal(403, exception.StatusCode);
        });
        Assert.Equal(ShortlistProposalStatus.PendingReview, accepted.Status);
        Assert.Equal(ShortlistProposalStatus.PendingReview, dismissed.Status);
    }

    [Fact]
    public void Dismissing_records_the_trimmed_reason()
    {
        var (proposal, _, _) = ProposalOfTwoInRunOfThree();

        proposal.Dismiss(Actor.Recruiter, "  Wrong profile.  ", new FakeClock());

        Assert.Equal(ShortlistProposalStatus.Dismissed, proposal.Status);
        Assert.Equal("Wrong profile.", proposal.DecisionReason);
        Assert.Equal("Wrong profile.", ((IHasAuditReason)proposal).AuditReason);
        Assert.Equal(new FakeClock().UtcNow, proposal.DecidedAt);
        Assert.Null(proposal.WasModified);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Dismissing_requires_a_reason(string reason)
    {
        var (proposal, _, _) = ProposalOfTwoInRunOfThree();

        var exception = Assert.Throws<FriendlyException>(() => proposal.Dismiss(Actor.Recruiter, reason, new FakeClock()));

        Assert.Equal(ScreeningErrorCodes.ShortlistReasonRequired, exception.Code);
        Assert.Equal(ShortlistProposalStatus.PendingReview, proposal.Status);
    }

    [Fact]
    public void A_dismissal_reason_has_a_maximum_length()
    {
        var (proposal, _, _) = ProposalOfTwoInRunOfThree();

        Assert.Equal(ScreeningErrorCodes.ShortlistReasonTooLong, Assert.Throws<FriendlyException>(() =>
            proposal.Dismiss(Actor.Recruiter, new string('x', ShortlistProposal.DecisionReasonMaxLength + 1), new FakeClock())).Code);

        proposal.Dismiss(Actor.Recruiter, new string('x', ShortlistProposal.DecisionReasonMaxLength), new FakeClock());
        Assert.Equal(ShortlistProposalStatus.Dismissed, proposal.Status);
    }

    [Fact]
    public void A_decided_proposal_cannot_be_decided_again()
    {
        var (accepted, proposed, runApplications) = ProposalOfTwoInRunOfThree();
        var (dismissed, _, _) = ProposalOfTwoInRunOfThree();
        accepted.Accept(proposed, runApplications, Actor.Recruiter, new FakeClock());
        dismissed.Dismiss(Actor.Recruiter, "No.", new FakeClock());

        var exceptions = new[]
        {
            Assert.Throws<ConflictException>(() => accepted.Accept(proposed, runApplications, Actor.Recruiter, new FakeClock())),
            Assert.Throws<ConflictException>(() => accepted.Dismiss(Actor.Recruiter, "No.", new FakeClock())),
            Assert.Throws<ConflictException>(() => dismissed.Accept(proposed, runApplications, Actor.Recruiter, new FakeClock())),
            Assert.Throws<ConflictException>(() => dismissed.Dismiss(Actor.Recruiter, "Again.", new FakeClock())),
        };

        Assert.All(exceptions, exception =>
        {
            Assert.Equal(ScreeningErrorCodes.ShortlistAlreadyDecided, exception.Code);
            Assert.Equal(409, exception.StatusCode);
        });
        Assert.Equal(ShortlistProposalStatus.Accepted, accepted.Status);
        Assert.Equal(ShortlistProposalStatus.Dismissed, dismissed.Status);
    }

    [Fact]
    public void A_pending_proposal_has_no_audit_reason()
    {
        var (proposal, _, _) = ProposalOfTwoInRunOfThree();

        Assert.Null(((IHasAuditReason)proposal).AuditReason);
    }
}
