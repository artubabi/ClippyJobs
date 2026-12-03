using ClippyJobs.McpServer.Domain.Documentation;

namespace ClippyJobs.McpServer.Domain.Tests;

public class ExcerptBudgetTests
{
    [Fact]
    public void The_budget_leaves_room_for_the_wrapper()
    {
        Assert.Equal(30_000, ExcerptBudget.For(32_000).Characters);
    }

    [Fact]
    public void Shrinking_takes_three_quarters_down_to_a_floor()
    {
        var budget = ExcerptBudget.For(32_000);

        Assert.Equal(22_500, budget.Shrink().Characters);
        while (budget.CanShrink)
        {
            budget = budget.Shrink();
        }

        Assert.Equal(1000, budget.Characters);
        Assert.Equal(1000, budget.Shrink().Characters);
    }
}
