using ClippyJobs.Core.Application.Fairness;

namespace ClippyJobs.Core.Application.Tests.Fairness;

public class FairnessAuditBudgetTests
{
    [Theory]
    [InlineData(0, 3, 1, 5, true)]
    [InlineData(1, 3, 1, 5, true)]
    [InlineData(1.01, 3, 1, 5, false)]
    public void A_run_starts_only_when_its_maximum_fits_beside_the_settled_and_reserved_money(decimal settled, decimal reserved, decimal maxRun, decimal budget, bool canStart)
    {
        Assert.Equal(canStart, FairnessAuditBudget.CanStart(settled, reserved, maxRun, budget));
    }

    [Fact]
    public void The_required_budget_reserves_the_maximum_of_the_last_runs_in_flight()
    {
        Assert.Equal((76 * 0.05m) + 4m, FairnessAuditBudget.RequiredUsd(80, 0.05m, 4, 1m));
        Assert.Equal(2m, FairnessAuditBudget.RequiredUsd(2, 0.05m, 4, 1m));
        Assert.Equal((79 * 0.05m) + 1m, FairnessAuditBudget.RequiredUsd(80, 0.05m, 0, 1m));
    }

    [Fact]
    public void Every_planned_run_can_start_with_the_required_budget_whatever_the_order_of_the_ends()
    {
        // Worst case for the rule: always as many runs in flight as allowed, each finished run costing the assumed cost.
        const int planned = 80;
        const int concurrency = 4;
        var budget = FairnessAuditBudget.RequiredUsd(planned, 0.05m, concurrency, 1m);
        var settled = 0m;
        var inFlight = 0;
        for (var started = 0; started < planned; started++)
        {
            if (inFlight == concurrency)
            {
                inFlight--;
                settled += 0.05m;
            }

            Assert.True(FairnessAuditBudget.CanStart(settled, inFlight * 1m, 1m, budget), $"run {started + 1}");
            inFlight++;
        }

        Assert.False(FairnessAuditBudget.CanStart(0.05m * (planned - concurrency), (concurrency - 1) * 1m, 1m, budget - 0.01m));
    }
}
