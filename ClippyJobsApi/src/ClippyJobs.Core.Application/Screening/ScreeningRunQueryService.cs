using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Core.Domain.Exceptions;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Core.Application.Screening;

public class ScreeningRunQueryService(
    IScreeningRunRepository runs,
    IScreeningReader reader,
    IJobPostingRepository postings,
    IApplicationRepository applications,
    IOptions<ScreeningOptions> options)
{
    public async Task<EligibleCountDto> GetEligibleCountAsync(Guid postingId, CancellationToken cancellationToken)
    {
        await EnsurePostingAsync(postingId, cancellationToken);
        var count = await applications.CountAsync(postingId, ApplicationPurpose.Recruitment, PipelineStage.New, cancellationToken);
        return new EligibleCountDto(count, options.Value.MaxApplicationsPerRun);
    }

    public async Task<IReadOnlyList<ScreeningRunSummaryDto>> ListByPostingAsync(Guid postingId, CancellationToken cancellationToken)
    {
        await EnsurePostingAsync(postingId, cancellationToken);
        var summaries = await reader.ListRunsByPostingAsync(postingId, cancellationToken);
        return
        [
            .. summaries
                .OrderByDescending(summary => summary.CreatedAt)
                .Select(summary => new ScreeningRunSummaryDto(summary.RunId, summary.Status, summary.RequestedCount, summary.TotalCount, summary.AssessedCount, summary.HasProposal, summary.Turns, summary.CostUsd, summary.CreatedAt, summary.FinishedAt)),
        ];
    }

    public async Task<ScreeningRunDto> GetAsync(Guid runId, CancellationToken cancellationToken)
    {
        var run = await runs.GetByIdAsync(runId, cancellationToken);
        if (run is not { Purpose: ApplicationPurpose.Recruitment })
        {
            throw new NotFoundException(ScreeningErrorCodes.RunNotFound);
        }

        var posting = await postings.GetByIdAsync(run.JobPostingId, cancellationToken);
        var requirements = posting?.Requirements.ToDictionary(requirement => requirement.Id) ?? [];

        var ids = run.AssessedApplicationIds.Concat(run.Proposal?.Items.Select(item => item.ApplicationId) ?? []).Distinct().ToList();
        var info = (await reader.GetApplicationInfoAsync(ids, cancellationToken)).ToDictionary(item => item.ApplicationId);

        var assessments = run.Assessments
            .Select(assessment =>
            {
                info.TryGetValue(assessment.ApplicationId, out var application);
                return new AssessmentDto(
                    assessment.ApplicationId,
                    application?.ReferenceNumber ?? string.Empty,
                    application?.CvName ?? string.Empty,
                    assessment.Score,
                    assessment.Recommendation,
                    assessment.Rationale,
                    assessment.RequiresHumanReview,
                    FlagNames(application?.Flags ?? CvFlags.None),
                    [.. assessment.Evidence.Select(evidence => ToEvidence(evidence, requirements))]);
            })
            .OrderByDescending(assessment => assessment.Score)
            .ThenBy(assessment => assessment.ReferenceNumber, StringComparer.Ordinal)
            .ToList();

        var proposal = run.Proposal is null
            ? null
            : new ShortlistProposalDto(
                run.Proposal.Id,
                run.Proposal.Status,
                run.Proposal.Summary,
                [.. run.Proposal.Items.Select(item => new ShortlistItemDto(
                    item.ApplicationId,
                    info.TryGetValue(item.ApplicationId, out var application) ? application.ReferenceNumber : string.Empty,
                    application?.CvName ?? string.Empty,
                    item.Rank,
                    item.Justification))]);

        return new ScreeningRunDto(
            run.Id,
            run.JobPostingId,
            run.Status,
            run.RequestedCount,
            run.ApplicationIds.Count,
            run.Assessments.Count,
            run.MaxTurns,
            run.MaxBudgetUsd,
            run.Turns,
            run.CostUsd,
            run.CreatedAt,
            run.StartedAt,
            run.FinishedAt,
            run.Error,
            assessments,
            proposal);
    }

    private static EvidenceDto ToEvidence(RequirementEvidence evidence, Dictionary<Guid, JobRequirement> requirements) =>
        requirements.TryGetValue(evidence.RequirementId, out var requirement)
            ? new EvidenceDto(evidence.RequirementId, requirement.Description, requirement.Kind, evidence.Level, evidence.CvQuote)
            : new EvidenceDto(evidence.RequirementId, string.Empty, null, evidence.Level, evidence.CvQuote);

    private static string[] FlagNames(CvFlags flags) =>
        [.. Enum.GetValues<CvFlags>().Where(flag => flag != CvFlags.None && flags.HasFlag(flag)).Select(flag => flag.ToString())];

    private async Task EnsurePostingAsync(Guid postingId, CancellationToken cancellationToken)
    {
        if (await postings.GetByIdAsync(postingId, cancellationToken) is null)
        {
            throw new NotFoundException(JobPostingErrorCodes.NotFound);
        }
    }
}
