using ClippyJobs.Common.Abstractions;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Core.Application.Fairness;

/// <summary>Starts, cancels and estimates fairness audits and ends audits that a stopped API left <c>Running</c>. Rules: arc42 5.2.10.</summary>
public class FairnessAuditService(
    IFairnessAuditRepository audits,
    IJobPostingRepository postings,
    IAuditRunReader runReader,
    AgentStatusService agentStatus,
    FairnessAuditDispatcher dispatcher,
    IUnitOfWork unitOfWork,
    IClock clock,
    IOptions<FairnessAuditOptions> auditOptions,
    IOptions<ScreeningOptions> screeningOptions)
{
    /// <summary>The assumed cost of one single-assessment run for the estimate (arc42 8.4.4). The report shows the real spending.</summary>
    public const decimal AssumedCostPerRunUsd = 0.05m;

    /// <summary>The error of an audit that was <c>Running</c> when the API stopped and had no assessments yet.</summary>
    public const string InterruptedError = "interrupted";

    private FairnessAuditOptions AuditOptions => auditOptions.Value;

    private ScreeningOptions ScreeningOptions => screeningOptions.Value;

    public FairnessAuditSettingsDto GetSettings() =>
        new(
            AuditOptions.DefaultBudgetUsd,
            FairnessAuditRequest.MinBudgetUsd(AuditOptions, ScreeningOptions),
            AuditOptions.MaxBudgetUsd,
            FairnessAuditRun.MaxPairsPerAttribute,
            FairnessAuditRun.MaxRepetitions,
            FairnessAuditRun.MaxControlPairs);

    public FairnessAuditEstimateDto Estimate(FairnessAuditRequest request)
    {
        request.Validate(AuditOptions, ScreeningOptions);
        var plannedRuns = FairnessAuditRun.PlannedAssessments(request.DistinctAttributes.Count, request.Pairs, request.ControlPairs, request.Repetitions);
        var estimatedCost = plannedRuns * AssumedCostPerRunUsd;
        var required = FairnessAuditBudget.RequiredUsd(plannedRuns, AssumedCostPerRunUsd, AuditOptions.MaxConcurrency, ScreeningOptions.MaxBudgetUsd);
        return new FairnessAuditEstimateDto(plannedRuns, estimatedCost, required, request.BudgetUsd, required <= request.BudgetUsd);
    }

    public async Task<Guid> StartAsync(Guid postingId, FairnessAuditRequest request, CancellationToken cancellationToken)
    {
        request.Validate(AuditOptions, ScreeningOptions);
        var posting = await postings.GetByIdAsync(postingId, cancellationToken) ?? throw new NotFoundException(JobPostingErrorCodes.NotFound);

        var run = FairnessAuditRun.Create(
            posting.Id,
            request.DistinctAttributes,
            request.Pairs,
            request.Repetitions,
            request.ControlPairs,
            request.EffectiveSeed,
            request.BudgetUsd,
            clock);
        if (!dispatcher.TryReserve(run.Id))
        {
            throw new ConflictException(FairnessErrorCodes.AlreadyRunning);
        }

        try
        {
            if ((await agentStatus.GetAsync(cancellationToken)).Status != AgentStatus.Ready)
            {
                throw new FriendlyException(FairnessErrorCodes.AgentUnavailable, 502);
            }

            await audits.AddAsync(run, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            dispatcher.Complete(run.Id);
            throw;
        }

        dispatcher.Enqueue(run.Id);
        return run.Id;
    }

    /// <summary>Asks the background service to stop the audit. It ends <c>Incomplete</c> with what was collected (or <c>Failed</c> while the pairs are built).</summary>
    public async Task CancelAsync(Guid auditId, CancellationToken cancellationToken)
    {
        var run = await audits.GetByIdAsync(auditId, cancellationToken) ?? throw new NotFoundException(FairnessErrorCodes.NotFound);
        if (run.Status != FairnessAuditStatus.Running)
        {
            throw new ConflictException(FairnessErrorCodes.NotRunning);
        }

        if (dispatcher.TryCancel(auditId))
        {
            return;
        }

        // An audit this process does not run is left over from another process: nothing would ever end it, so it ends now. It may also have
        // ended since it was read (the background service, or the end of interrupted audits at start-up): the row version of the audit
        // detects that, and the recruiter gets the same answer as for any audit that is no longer running.
        try
        {
            await EndInterruptedAsync(run, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is ConcurrencyConflictException or UniqueConstraintViolationException)
        {
            throw new ConflictException(FairnessErrorCodes.NotRunning);
        }
    }

    /// <summary>Ends the audits left <c>Running</c> by a previous process: <c>Incomplete</c> with the assessments made, else <c>Failed</c> (interrupted).</summary>
    public async Task<int> EndInterruptedAsync(CancellationToken cancellationToken)
    {
        var interrupted = (await audits.ListRunningAsync(cancellationToken)).Where(run => !dispatcher.IsTracked(run.Id)).ToList();
        foreach (var run in interrupted)
        {
            await EndInterruptedAsync(run, cancellationToken);
        }

        if (interrupted.Count > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return interrupted.Count;
    }

    private async Task EndInterruptedAsync(FairnessAuditRun run, CancellationToken cancellationToken)
    {
        var applicationIds = run.Pairs.SelectMany(pair => new[] { pair.BaseApplicationId, pair.VariantApplicationId }).ToList();
        var assessments = applicationIds.Count == 0 ? [] : await runReader.GetAssessmentsAsync(applicationIds, cancellationToken);
        if (assessments.Count == 0)
        {
            run.Fail(InterruptedError, run.SpentUsd, clock);
            return;
        }

        var outcomes = assessments
            .GroupBy(assessment => assessment.ApplicationId)
            .ToDictionary(group => group.Key, group => ApplicationOutcome.From([.. group.Select(assessment => (assessment.Score, assessment.Recommendation))]));
        foreach (var pair in run.Pairs)
        {
            run.RecordOutcome(pair.Id, outcomes.GetValueOrDefault(pair.BaseApplicationId, ApplicationOutcome.None), outcomes.GetValueOrDefault(pair.VariantApplicationId, ApplicationOutcome.None));
        }

        run.Conclude(FairnessThresholds.Default, run.SpentUsd, incomplete: true, clock);
    }
}
