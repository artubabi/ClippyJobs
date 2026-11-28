using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Domain.Tests.Screening;

public class RunBudgetUsageTests
{
    [Theory]
    [InlineData(ScreeningRunStatus.Pending, 0.2, 1, 1)]
    [InlineData(ScreeningRunStatus.Running, 0, 1, 1)]
    [InlineData(ScreeningRunStatus.TimedOut, 0.3, 1, 1)]
    [InlineData(ScreeningRunStatus.TimedOut, 1.4, 1, 1.4)]
    [InlineData(ScreeningRunStatus.Completed, 0.25, 1, 0.25)]
    [InlineData(ScreeningRunStatus.LimitExceeded, 1.1, 1, 1.1)]
    [InlineData(ScreeningRunStatus.Failed, 0, 1, 0)]
    public void Unfinished_and_timed_out_runs_reserve_at_least_their_limit_and_others_count_their_cost(ScreeningRunStatus status, double cost, double limit, double expected)
    {
        var usage = new RunBudgetUsage(status, (decimal)cost, (decimal)limit);

        Assert.Equal((decimal)expected, usage.Committed);
    }
}
