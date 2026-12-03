using System.Text.Json;
using ClippyJobs.McpServer.Domain.Api;
using ClippyJobs.McpServer.Domain.Fairness;
using ClippyJobs.McpServer.Domain.Tools;
using ClippyJobs.McpServer.Infrastructure.Json;

namespace ClippyJobs.McpServer.Infrastructure.Tests;

public class JsonResponseProjectorTests
{
    private static readonly Guid ApplicationId = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");

    private const string Run = """
        {"id":"aaaaaaaa-0000-0000-0000-000000000001","status":"Completed","unknownField":"dropped",
         "assessments":[{"applicationId":"bbbbbbbb-0000-0000-0000-000000000002","score":90,"recommendation":"Shortlist","rationale":"because","evidence":[{"cvQuote":"q"}]}],
         "proposal":{"id":"p","items":[{"applicationId":"bbbbbbbb-0000-0000-0000-000000000002","rank":1,"justification":"best"}]}}
        """;

    private readonly JsonResponseProjector _projector = new();

    [Fact]
    public void Forbidden_fields_are_removed_at_any_depth()
    {
        var result = _projector.RemoveForbiddenFields(new RawJson("""{"id":1,"sanitizedText":"secret cv","list":[{"pdf":"AAAA","name":"a"}]}"""));

        Assert.Equal("""{"id":1,"list":[{"name":"a"}]}""", result.Text);
    }

    [Fact]
    public void A_run_is_an_overview_without_rationale_justification_or_unknown_fields()
    {
        var result = _projector.RunOverview(new RawJson(Run), null);

        Assert.Equal(RunOverviewProblem.None, result.Problem);
        Assert.DoesNotContain("because", result.Overview!.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("best", result.Overview.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("unknownField", result.Overview.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void An_application_id_adds_its_assessment_and_proposal_item()
    {
        var result = _projector.RunOverview(new RawJson(Run), ApplicationId);

        var application = JsonDocument.Parse(result.Overview!.Text).RootElement.GetProperty("application");
        Assert.Equal("because", application.GetProperty("assessment").GetProperty("rationale").GetString());
        Assert.Equal("best", application.GetProperty("proposalItem").GetProperty("justification").GetString());
    }

    [Fact]
    public void An_application_without_assessment_and_proposal_item_is_not_in_the_run()
    {
        Assert.Equal(RunOverviewProblem.ApplicationNotInRun, _projector.RunOverview(new RawJson(Run), Guid.NewGuid()).Problem);
    }

    [Fact]
    public void A_run_that_is_not_an_object_has_an_unexpected_shape()
    {
        Assert.Equal(RunOverviewProblem.UnexpectedShape, _projector.RunOverview(new RawJson("[]"), null).Problem);
    }

    [Fact]
    public void The_budget_is_the_budget_block_of_the_dashboard_only()
    {
        var budget = _projector.Budget(new RawJson("""{"budget":{"spentUsd":1.5,"dailyLimitUsd":10},"pipeline":[]}"""));

        Assert.Equal("""{"spentUsd":1.5,"dailyLimitUsd":10}""", budget.Text);
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(0, 10, 0, 10)]
    [InlineData(95, 50, 95, 5)]
    public void The_pairs_come_in_the_requested_page(int from, int count, int expectedFrom, int expectedLength)
    {
        var pairs = string.Join(',', Enumerable.Range(0, 100).Select(i => $$"""{"n":{{i}}}"""));

        var page = _projector.PagePairs(new RawJson($$"""{"id":"x","pairs":[{{pairs}}]}"""), PairPage.Of(from, count));

        var data = JsonDocument.Parse(page.Text).RootElement;
        Assert.Equal(100, data.GetProperty("pairCount").GetInt32());
        Assert.Equal(expectedFrom, data.GetProperty("pairsFrom").GetInt32());
        Assert.Equal(expectedLength, data.GetProperty("pairs").GetArrayLength());
    }

    [Fact]
    public void An_application_list_is_projected_to_the_allow_list()
    {
        var result = _projector.Project(new RawJson("""[{"id":"1","referenceNumber":"R","sanitizedText":"cv","secret":"x"}]"""), Projection.ApplicationLine);

        Assert.Equal("""[{"id":"1","referenceNumber":"R"}]""", result.Text);
    }
}
