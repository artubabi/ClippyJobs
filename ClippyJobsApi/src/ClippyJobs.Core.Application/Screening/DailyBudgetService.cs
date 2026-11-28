using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Core.Application.Screening;

public sealed record DailyBudgetUsage(decimal CommittedUsd, decimal DailyLimitUsd, decimal RunBudgetUsd)
{
    public bool HasRoomForRun => CommittedUsd + RunBudgetUsd <= DailyLimitUsd;
}

/// <summary>The daily screening budget of the current UTC day. Rule: arc42 5.2.8, step 3.</summary>
public class DailyBudgetService(IScreeningRunRepository runs, IClock clock, IOptions<ScreeningOptions> options)
{
    public async Task<DailyBudgetUsage> GetTodayAsync(CancellationToken cancellationToken)
    {
        var dayStart = new DateTimeOffset(clock.UtcNow.UtcDateTime.Date, TimeSpan.Zero);
        var usages = await runs.ListBudgetUsageSinceAsync(dayStart, cancellationToken);
        return new DailyBudgetUsage(usages.Sum(usage => usage.Committed), options.Value.DailyBudgetUsd, options.Value.MaxBudgetUsd);
    }
}
