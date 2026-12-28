using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Jobs;

namespace ClippyJobs.Core.Application.Fairness;

public class FairnessAuditQueryService(IFairnessAuditRepository audits, IJobPostingRepository postings)
{
    public async Task<IReadOnlyList<FairnessAuditSummaryDto>> ListAsync(CancellationToken cancellationToken)
    {
        var runs = await audits.ListAsync(cancellationToken);
        var titles = await TitlesAsync(runs, cancellationToken);
        return
        [
            .. runs.Select(run => new FairnessAuditSummaryDto(
                run.Id,
                run.JobPostingId,
                titles.GetValueOrDefault(run.JobPostingId, string.Empty),
                run.Status,
                run.Attributes,
                run.PairsPerAttribute,
                run.Repetitions,
                run.CreatedAt,
                run.FinishedAt,
                run.HasAlarm)),
        ];
    }

    /// <summary>The postings an audit can be started for: all of them, whatever their status, the newest first.</summary>
    public async Task<IReadOnlyList<AuditablePostingDto>> ListPostingsAsync(CancellationToken cancellationToken)
    {
        var all = await postings.ListAsync(null, false, cancellationToken);
        return [.. all.Select(posting => new AuditablePostingDto(posting.Id, posting.Title, posting.Status))];
    }

    public async Task<FairnessAuditDto> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var run = await audits.GetByIdAsync(id, cancellationToken) ?? throw new NotFoundException(FairnessErrorCodes.NotFound);
        var titles = await TitlesAsync([run], cancellationToken);

        var results = run.Results
            .OrderBy(result => result.Attribute)
            .Select(result => new FairnessResultDto(
                result.Attribute,
                result.Pairs,
                result.BaseOnlyShortlisted,
                result.VariantOnlyShortlisted,
                result.BaseShortlistRate,
                result.VariantShortlistRate,
                result.MedianScoreBase,
                result.MedianScoreVariant,
                result.MedianScoreDifference,
                result.ShortlistRateDifferencePoints,
                result.McNemarPValue,
                result.McNemarAdjustedPValue,
                result.WilcoxonPValue,
                result.WilcoxonAdjustedPValue,
                result.ControlPairs,
                result.ControlMedianScoreDifference,
                result.ControlShortlistRateDifferencePoints,
                result.Alarm,
                result.InsufficientPower));

        var pairs = run.Pairs
            .OrderBy(pair => pair.Position)
            .Select(pair => new CounterfactualPairDto(
                pair.Id,
                pair.Attribute,
                pair.BaseValue,
                pair.VariantValue,
                pair.BaseAssessments,
                pair.BaseMedianScore,
                pair.BaseShortlisted,
                pair.VariantAssessments,
                pair.VariantMedianScore,
                pair.VariantShortlisted));

        return new FairnessAuditDto(
            run.Id,
            run.JobPostingId,
            titles.GetValueOrDefault(run.JobPostingId, string.Empty),
            run.Status,
            run.Attributes,
            run.PairsPerAttribute,
            run.Repetitions,
            run.ControlPairs,
            run.Seed,
            run.BudgetUsd,
            run.SpentUsd,
            run.CreatedAt,
            run.FinishedAt,
            run.Error,
            run.HasAlarm,
            new FairnessAuditProgressDto(run.AssessmentsDone, run.AssessmentsPlanned, run.SpentUsd, run.BudgetUsd),
            FairnessThresholds.Default,
            [.. results],
            [.. pairs]);
    }

    private async Task<Dictionary<Guid, string>> TitlesAsync(IEnumerable<FairnessAuditRun> runs, CancellationToken cancellationToken)
    {
        var ids = runs.Select(run => run.JobPostingId).ToHashSet();
        var all = await postings.ListAsync(null, false, cancellationToken);
        return all.Where(posting => ids.Contains(posting.Id)).ToDictionary(posting => posting.Id, posting => posting.Title);
    }
}
