using ClippyJobs.Common.Abstractions;

namespace ClippyJobs.Core.Domain.Screening;

public sealed record RunBudgetUsage(ScreeningRunStatus Status, decimal CostUsd, decimal MaxBudgetUsd)
{
    /// <summary>What the run counts against the daily budget. Rule: arc42 5.2.8, step 3.</summary>
    public decimal Committed => Status is ScreeningRunStatus.Pending or ScreeningRunStatus.Running or ScreeningRunStatus.TimedOut
        ? Math.Max(CostUsd, MaxBudgetUsd)
        : CostUsd;
}

public interface IScreeningRunRepository : IRepository<ScreeningRun>
{
    Task<ScreeningRun?> GetByProposalIdAsync(Guid proposalId, CancellationToken cancellationToken);

    Task<IReadOnlyList<RunBudgetUsage>> ListBudgetUsageSinceAsync(DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Runs in <c>Pending</c> or <c>Running</c> that were created before the given moment.</summary>
    Task<IReadOnlyList<ScreeningRun>> ListUnfinishedCreatedBeforeAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken);
}
