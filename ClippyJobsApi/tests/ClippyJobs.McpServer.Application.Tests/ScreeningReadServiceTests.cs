using System.Text.Json;

namespace ClippyJobs.McpServer.Application.Tests;

public class ScreeningReadServiceTests
{
    private static readonly Guid RunId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid ApplicationId = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");

    private const string Run = """
        {"id":"aaaaaaaa-0000-0000-0000-000000000001","status":"Completed","unknownField":"dropped",
         "assessments":[{"applicationId":"bbbbbbbb-0000-0000-0000-000000000002","score":90,"recommendation":"Shortlist","rationale":"because","evidence":[{"cvQuote":"q"}]}],
         "proposal":{"id":"p","items":[{"applicationId":"bbbbbbbb-0000-0000-0000-000000000002","rank":1,"justification":"best"}]}}
        """;

    [Fact]
    public async Task A_run_is_an_overview_without_rationale_or_justification()
    {
        var output = await Service(new FakeRecruiterApi().Json($"screening-runs/{RunId}", Run)).GetRunAsync(RunId, null, CancellationToken.None);

        Assert.False(output.IsError, output.Text);
        Assert.DoesNotContain("because", output.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("best", output.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("unknownField", output.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_application_id_adds_its_assessment_and_proposal_item()
    {
        var output = await Service(new FakeRecruiterApi().Json($"screening-runs/{RunId}", Run)).GetRunAsync(RunId, ApplicationId, CancellationToken.None);

        var application = JsonDocument.Parse(output.Text).RootElement.GetProperty("data").GetProperty("application");
        Assert.Equal("because", application.GetProperty("assessment").GetProperty("rationale").GetString());
        Assert.Equal("best", application.GetProperty("proposalItem").GetProperty("justification").GetString());
    }

    [Fact]
    public async Task An_application_without_assessment_and_proposal_item_is_not_found()
    {
        var output = await Service(new FakeRecruiterApi().Json($"screening-runs/{RunId}", Run)).GetRunAsync(RunId, Guid.NewGuid(), CancellationToken.None);

        Assert.True(output.IsError);
        Assert.Equal("screening.application_not_found", JsonDocument.Parse(output.Text).RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task The_budget_is_the_budget_block_of_the_dashboard_only()
    {
        var api = new FakeRecruiterApi().Json("dashboard", """{"budget":{"spentUsd":1.5,"dailyLimitUsd":10},"pipeline":[]}""");

        var output = await Service(api).GetBudgetStatusAsync(CancellationToken.None);

        var data = JsonDocument.Parse(output.Text).RootElement.GetProperty("data");
        Assert.Equal(1.5, data.GetProperty("spentUsd").GetDouble());
        Assert.False(data.TryGetProperty("pipeline", out _));
    }

    [Fact]
    public async Task Runs_of_one_posting_or_of_all_postings_use_their_own_endpoint()
    {
        var postingId = Guid.NewGuid();
        var api = new FakeRecruiterApi().Json("screening-runs", "[]").Json($"job-postings/{postingId}/screening-runs", "[]");
        var service = Service(api);

        await service.ListRunsAsync(null, CancellationToken.None);
        await service.ListRunsAsync(postingId, CancellationToken.None);

        Assert.Equal(["screening-runs", $"job-postings/{postingId}/screening-runs"], api.Requests);
    }

    private static ScreeningReadService Service(FakeRecruiterApi api)
    {
        var results = FakeRecruiterApi.Results();
        return new ScreeningReadService(new ApiReader(api, results), results);
    }
}
