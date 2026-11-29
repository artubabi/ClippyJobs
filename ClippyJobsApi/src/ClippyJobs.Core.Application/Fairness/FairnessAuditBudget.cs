namespace ClippyJobs.Core.Application.Fairness;

/// <summary>
/// The budget rule of an audit (arc42 8.4.4), used by <see cref="AssessmentCollector"/> before every start and by the estimate, so both agree.
/// Every run in flight reserves the maximum a run may cost; a finished run counts with its cost.
/// </summary>
public static class FairnessAuditBudget
{
    public static bool CanStart(decimal settledUsd, decimal reservedUsd, decimal maxRunCostUsd, decimal budgetUsd) =>
        settledUsd + reservedUsd + maxRunCostUsd <= budgetUsd;

    /// <summary>
    /// The smallest budget with which <see cref="CanStart"/> lets every planned run start when each run costs at most <paramref name="costPerRunUsd"/>:
    /// the last run may start while <paramref name="concurrency"/> − 1 others are still in flight, so the runs before them are settled at their cost
    /// and the last <paramref name="concurrency"/> runs are reserved at their maximum.
    /// </summary>
    public static decimal RequiredUsd(int plannedRuns, decimal costPerRunUsd, int concurrency, decimal maxRunCostUsd)
    {
        var inFlight = Math.Min(Math.Max(1, concurrency), plannedRuns);
        return ((plannedRuns - inFlight) * costPerRunUsd) + (inFlight * maxRunCostUsd);
    }
}
