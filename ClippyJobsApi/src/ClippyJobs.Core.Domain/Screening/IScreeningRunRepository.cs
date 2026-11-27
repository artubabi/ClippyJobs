using ClippyJobs.Core.Domain.Abstractions;

namespace ClippyJobs.Core.Domain.Screening;

public sealed record RunBudgetUsage(ScreeningRunStatus Status, decimal CostUsd, decimal MaxBudgetUsd);

public interface IScreeningRunRepository : IRepository<ScreeningRun>
{
    Task<ScreeningRun?> GetByProposalIdAsync(Guid proposalId, CancellationToken cancellationToken);

    Task<IReadOnlyList<RunBudgetUsage>> ListBudgetUsageSinceAsync(DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Runs in <c>Pending</c> or <c>Running</c> that were created before the given moment.</summary>
    Task<IReadOnlyList<ScreeningRun>> ListUnfinishedCreatedBeforeAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken);
}
