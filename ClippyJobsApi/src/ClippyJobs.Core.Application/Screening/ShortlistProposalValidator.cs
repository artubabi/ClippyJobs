using System.Globalization;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Application.Screening;

public static class ShortlistProposalValidator
{
    public static ShortlistProposal Validate(ShortlistProposalSubmission submission, ScreeningRun run)
    {
        var submitted = submission.Items ?? [];
        if (submitted.Any(item => !run.Includes(item.ApplicationId)))
        {
            throw new NotFoundException(ScreeningErrorCodes.ApplicationNotFound);
        }

        var errors = new FieldErrorCollector();
        var assessed = run.AssessedApplicationIds.ToHashSet();
        var summary = (submission.Summary ?? string.Empty).Trim();

        if (summary.Length == 0)
        {
            errors.Add("summary", "required");
        }
        else if (summary.Length > ShortlistProposal.SummaryMaxLength)
        {
            errors.Add("summary", "too_long");
        }

        if (run.LeaksCanary(summary))
        {
            errors.Add("summary", "canary_leak");
        }

        if (submission.Items is null)
        {
            errors.Add("items", "required");
        }

        var items = new List<ShortlistProposalItem>();
        var ranks = new HashSet<int>();
        var applications = new HashSet<Guid>();
        for (var index = 0; index < submitted.Count; index++)
        {
            var item = ShortlistProposalItem.Create(submitted[index].ApplicationId, submitted[index].Rank, submitted[index].Justification ?? string.Empty);
            var field = $"items[{index.ToString(CultureInfo.InvariantCulture)}]";
            items.Add(item);

            if (item.Rank < 1)
            {
                errors.Add($"{field}.rank", "out_of_range");
            }
            else if (!ranks.Add(item.Rank))
            {
                errors.Add($"{field}.rank", "duplicate");
            }

            if (!applications.Add(item.ApplicationId))
            {
                errors.Add($"{field}.applicationId", "duplicate");
            }

            if (!assessed.Contains(item.ApplicationId))
            {
                errors.Add($"{field}.applicationId", "not_assessed");
            }

            if (item.Justification.Length == 0)
            {
                errors.Add($"{field}.justification", "required");
            }
            else if (item.Justification.Length > ShortlistProposal.JustificationMaxLength)
            {
                errors.Add($"{field}.justification", "too_long");
            }

            if (run.LeaksCanary(item.Justification))
            {
                errors.Add($"{field}.justification", "canary_leak");
            }
        }

        errors.ThrowIfAny(ScreeningErrorCodes.ShortlistProposalInvalid);
        return ShortlistProposal.Create(items, summary);
    }
}
