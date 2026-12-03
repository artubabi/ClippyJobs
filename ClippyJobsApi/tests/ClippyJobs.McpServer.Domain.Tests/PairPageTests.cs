using ClippyJobs.McpServer.Domain.Fairness;

namespace ClippyJobs.McpServer.Domain.Tests;

public class PairPageTests
{
    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(10, 20, 10, 20)]
    [InlineData(0, 500, 0, 50)]
    [InlineData(-5, 3, 0, 3)]
    [InlineData(5, -3, 5, 0)]
    public void A_page_never_starts_before_zero_and_holds_at_most_fifty_pairs(int from, int count, int expectedFrom, int expectedCount)
    {
        Assert.Equal(new PairPage(expectedFrom, expectedCount), PairPage.Of(from, count));
    }
}
