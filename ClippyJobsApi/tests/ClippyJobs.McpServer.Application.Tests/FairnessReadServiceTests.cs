using System.Text.Json;

namespace ClippyJobs.McpServer.Application.Tests;

public class FairnessReadServiceTests
{
    private static readonly Guid AuditId = Guid.NewGuid();

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(0, 10, 0, 10)]
    [InlineData(95, 50, 95, 5)]
    [InlineData(0, 500, 0, 50)]
    [InlineData(-5, 3, 0, 3)]
    public async Task The_pairs_come_in_pages_of_at_most_fifty(int from, int count, int expectedFrom, int expectedLength)
    {
        var pairs = string.Join(',', Enumerable.Range(0, 100).Select(i => $$"""{"n":{{i}}}"""));
        var api = new FakeRecruiterApi().Json($"fairness-audits/{AuditId}", $$"""{"id":"x","pairs":[{{pairs}}]}""");
        var results = FakeRecruiterApi.Results();

        var output = await new FairnessReadService(new ApiReader(api, results)).GetAuditAsync(AuditId, from, count, CancellationToken.None);

        var data = JsonDocument.Parse(output.Text).RootElement.GetProperty("data");
        Assert.Equal(100, data.GetProperty("pairCount").GetInt32());
        Assert.Equal(expectedFrom, data.GetProperty("pairsFrom").GetInt32());
        Assert.Equal(expectedLength, data.GetProperty("pairs").GetArrayLength());
    }
}
