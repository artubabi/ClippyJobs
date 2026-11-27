using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Application.Screening;

internal static class ShortlistProposalMapper
{
    public static ShortlistProposalDto ToDto(ScreeningRun run, ShortlistProposal proposal, IReadOnlyDictionary<Guid, ScreeningApplicationInfo> applications) =>
        new(
            proposal.Id,
            run.Id,
            proposal.Status,
            proposal.Summary,
            proposal.WasModified,
            proposal.DecisionReason,
            proposal.DecidedAt,
            [.. proposal.Items.Select(item => new ShortlistItemDto(
                item.ApplicationId,
                applications.TryGetValue(item.ApplicationId, out var application) ? application.ReferenceNumber : string.Empty,
                application?.CvName ?? string.Empty,
                item.Rank,
                item.Justification))]);
}
