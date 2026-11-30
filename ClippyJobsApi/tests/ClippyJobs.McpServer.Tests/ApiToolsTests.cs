using System.Net;
using System.Text.Json;
using ClippyJobs.McpServer.Api.Tools;
using ClippyJobs.McpServer.Domain;
using ModelContextProtocol.Protocol;

namespace ClippyJobs.McpServer.Tests;

/// <summary>Every API tool against the fake API: success, 404, 403, upstream error, unreachable API and oversized results.</summary>
public class ApiToolsTests
{
    private static readonly Guid Id = Guid.Parse("11111111-2222-3333-4444-555555555555");

    public sealed record ToolCase(string Tool, string Path, Func<ToolHarness, Task<CallToolResult>> Invoke)
    {
        public override string ToString() => Tool;
    }

    public static TheoryData<ToolCase> Cases() =>
    [
        new("list_postings", "/job-postings", api => PostingTools.ListPostingsAsync(api.Postings, CancellationToken.None)),
        new("get_posting", $"/job-postings/{Id}", api => PostingTools.GetPostingAsync(api.Postings, Id, CancellationToken.None)),
        new("list_applications", $"/job-postings/{Id}/applications", api => PipelineTools.ListApplicationsAsync(api.Pipeline, Id, null, CancellationToken.None)),
        new("get_application", $"/applications/{Id}", api => PipelineTools.GetApplicationAsync(api.Pipeline, Id, CancellationToken.None)),
        new("list_screening_runs", "/screening-runs", api => ScreeningTools.ListScreeningRunsAsync(api.Screening, null, CancellationToken.None)),
        new("get_screening_run", $"/screening-runs/{Id}", api => ScreeningTools.GetScreeningRunAsync(api.Screening, Id, null, CancellationToken.None)),
        new("get_budget_status", "/dashboard", api => ScreeningTools.GetBudgetStatusAsync(api.Screening, CancellationToken.None)),
        new("get_agent_status", "/agent-status", api => ScreeningTools.GetAgentStatusAsync(api.Screening, CancellationToken.None)),
        new("list_fairness_audits", "/fairness-audits", api => FairnessTools.ListFairnessAuditsAsync(api.Fairness, CancellationToken.None)),
        new("get_fairness_audit", $"/fairness-audits/{Id}", api => FairnessTools.GetFairnessAuditAsync(api.Fairness, Id, 0, 0, CancellationToken.None)),
    ];

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task A_tool_reads_its_endpoint_with_the_recruiter_token_and_wraps_the_answer_as_data(ToolCase tool)
    {
        var harness = new ToolHarness();
        harness.Api.Json(tool.Path, """{"budget":{"spentUsd":1.5},"value":"x"}""");

        var result = await tool.Invoke(harness);

        var data = ToolHarness.Data(result);
        Assert.NotEqual(JsonValueKind.Undefined, data.ValueKind);
        Assert.Equal(tool.Tool, JsonDocument.Parse(ToolHarness.Text(result)).RootElement.GetProperty("tool").GetString());
        var request = Assert.Single(harness.Api.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(tool.Path, request.PathAndQuery);
        Assert.Equal($"Bearer {ToolHarness.Token}", request.Authorization);
        Assert.Equal(ToolHarness.CorrelationId, request.CorrelationId);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task A_not_found_answer_keeps_the_code_of_the_api(ToolCase tool)
    {
        var harness = new ToolHarness();
        harness.Api.Json(tool.Path, """{"code":"job_posting.not_found","correlationId":"abc","detail":"internal detail"}""", HttpStatusCode.NotFound);

        var error = ToolHarness.Error(await tool.Invoke(harness));

        Assert.Equal("job_posting.not_found", error.GetProperty("code").GetString());
        Assert.Equal(404, error.GetProperty("status").GetInt32());
        Assert.DoesNotContain("internal detail", error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task A_forbidden_answer_such_as_for_an_agent_token_is_a_clear_tool_error(ToolCase tool)
    {
        var harness = new ToolHarness();
        harness.Api.Json(tool.Path, """{"code":"auth.forbidden"}""", HttpStatusCode.Forbidden);

        var error = ToolHarness.Error(await tool.Invoke(harness));

        Assert.Equal("auth.forbidden", error.GetProperty("code").GetString());
        Assert.Equal(403, error.GetProperty("status").GetInt32());
        Assert.Contains("recruiter", error.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Single(harness.Api.Requests);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task An_upstream_failure_is_a_tool_error_without_details(ToolCase tool)
    {
        var harness = new ToolHarness();
        harness.Api.Json(tool.Path, """{"code":"unexpected_error","detail":"stack trace"}""", HttpStatusCode.InternalServerError);

        var error = ToolHarness.Error(await tool.Invoke(harness));

        Assert.Equal("upstream_error", error.GetProperty("code").GetString());
        Assert.Equal(500, error.GetProperty("status").GetInt32());
        Assert.DoesNotContain("stack trace", error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task An_unreachable_api_is_a_tool_error(ToolCase tool)
    {
        var harness = new ToolHarness();
        harness.Api.Failure = new HttpRequestException("connection refused");

        var error = ToolHarness.Error(await tool.Invoke(harness));

        Assert.Equal("upstream_unavailable", error.GetProperty("code").GetString());
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task An_oversized_result_is_refused_instead_of_cut(ToolCase tool)
    {
        var harness = new ToolHarness(maxResultCharacters: 1000);
        var big = new string('a', 2000);
        harness.Api.Json(tool.Path, $$"""{"budget":{"note":"{{big}}"},"value":"{{big}}","error":"{{big}}","rejectionReason":"{{big}}","cvName":"{{big}}"}""");

        var result = await tool.Invoke(harness);

        var error = ToolHarness.Error(result);
        Assert.Equal("result_too_large", error.GetProperty("code").GetString());
        Assert.DoesNotContain(big, ToolHarness.Text(result), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_api_answer_above_the_response_limit_is_not_read()
    {
        var harness = new ToolHarness(maxApiResponseBytes: 2048);
        harness.Api.Json("/job-postings", $$"""[{"title":"{{new string('a', 5000)}}"}]""");

        var error = ToolHarness.Error(await PostingTools.ListPostingsAsync(harness.Postings, CancellationToken.None));

        Assert.Equal("upstream_response_too_large", error.GetProperty("code").GetString());
    }

    [Fact]
    public async Task An_expired_token_is_reported_as_unauthenticated()
    {
        var harness = new ToolHarness();
        harness.Api.Json("/job-postings", """{"code":"auth.unauthenticated"}""", HttpStatusCode.Unauthorized);

        var error = ToolHarness.Error(await PostingTools.ListPostingsAsync(harness.Postings, CancellationToken.None));

        Assert.Equal("auth.unauthenticated", error.GetProperty("code").GetString());
        Assert.Equal(401, error.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task The_application_detail_never_carries_cv_text()
    {
        var harness = new ToolHarness();
        harness.Api.Json($"/applications/{Id}", """
            {"id":"a","stage":"Assessed","sanitizedText":"CV TEXT","SanitizedText":"CV TEXT 2","flags":["HiddenText"],
             "assessment":{"score":80,"rationale":"Good","cvText":"CV TEXT 3","evidence":[{"cvQuote":"5 years of C#","extractedText":"CV TEXT 4"}]},
             "history":[{"actor":"Recruiter","action":"Stage: New → Assessed","originalPdf":"JVBERi0x"}]}
            """);

        var result = await PipelineTools.GetApplicationAsync(harness.Pipeline, Id, CancellationToken.None);

        var text = ToolHarness.Text(result);
        Assert.DoesNotContain("CV TEXT", text, StringComparison.Ordinal);
        Assert.DoesNotContain("JVBERi0x", text, StringComparison.Ordinal);
        var data = ToolHarness.Data(result);
        Assert.Equal(80, data.GetProperty("assessment").GetProperty("score").GetInt32());
        Assert.Equal("5 years of C#", data.GetProperty("assessment").GetProperty("evidence")[0].GetProperty("cvQuote").GetString());
        Assert.Equal("HiddenText", data.GetProperty("flags")[0].GetString());
    }

    [Fact]
    public async Task The_pipeline_summary_counts_every_stage_from_the_dashboard_without_listing_applications()
    {
        var harness = new ToolHarness();
        harness.Api.Json($"/job-postings/{Id}", """{"id":"x","title":"Backend","status":"Published"}""");
        harness.Api.Json("/dashboard", $$"""
            {"pipeline":[{"jobPostingId":"{{Guid.NewGuid()}}","stages":[{"stage":"New","count":9}]},
                         {"jobPostingId":"{{Id}}","title":"Backend","status":"Published","stages":[{"stage":"New","count":2},{"stage":"Assessed","count":0},{"stage":"Shortlisted","count":1},{"stage":"Interviewed","count":0},{"stage":"Offer","count":0},{"stage":"Rejected","count":1}]}]}
            """);

        var data = ToolHarness.Data(await PipelineTools.PipelineSummaryAsync(harness.Pipeline, Id, CancellationToken.None));

        Assert.Equal(Id.ToString(), data.GetProperty("jobPostingId").GetString());
        Assert.Equal("Backend", data.GetProperty("title").GetString());
        Assert.Equal(4, data.GetProperty("total").GetInt32());
        var stages = data.GetProperty("stages").EnumerateObject().Select(stage => (stage.Name, stage.Value.GetInt32())).ToList();
        Assert.Equal([("New", 2), ("Assessed", 0), ("Shortlisted", 1), ("Interviewed", 0), ("Offer", 0), ("Rejected", 1)], stages);
        Assert.DoesNotContain(harness.Api.Requests, request => request.PathAndQuery.EndsWith("/applications", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_draft_posting_has_no_applications_in_the_pipeline_summary()
    {
        var harness = new ToolHarness();
        harness.Api.Json($"/job-postings/{Id}", """{"title":"Draft","status":"Draft"}""");
        harness.Api.Json("/dashboard", """{"pipeline":[]}""");

        var data = ToolHarness.Data(await PipelineTools.PipelineSummaryAsync(harness.Pipeline, Id, CancellationToken.None));

        Assert.Equal(0, data.GetProperty("total").GetInt32());
        Assert.All(data.GetProperty("stages").EnumerateObject(), stage => Assert.Equal(0, stage.Value.GetInt32()));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "job_posting.not_found")]
    [InlineData(HttpStatusCode.Forbidden, "auth.forbidden")]
    public async Task The_pipeline_summary_of_an_unknown_or_forbidden_posting_is_an_error(HttpStatusCode status, string code)
    {
        var harness = new ToolHarness();
        harness.Api.Json($"/job-postings/{Id}", $$"""{"code":"{{code}}"}""", status);

        var error = ToolHarness.Error(await PipelineTools.PipelineSummaryAsync(harness.Pipeline, Id, CancellationToken.None));

        Assert.Equal(code, error.GetProperty("code").GetString());
        Assert.DoesNotContain(harness.Api.Requests, request => request.PathAndQuery == "/dashboard");
    }

    [Fact]
    public async Task A_failing_dashboard_fails_the_pipeline_summary()
    {
        var harness = new ToolHarness();
        harness.Api.Json($"/job-postings/{Id}", """{"title":"Backend"}""");
        harness.Api.Json("/dashboard", """{"code":"unexpected_error"}""", HttpStatusCode.InternalServerError);

        var error = ToolHarness.Error(await PipelineTools.PipelineSummaryAsync(harness.Pipeline, Id, CancellationToken.None));

        Assert.Equal("upstream_error", error.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Applications_can_be_filtered_by_stage()
    {
        var harness = new ToolHarness();
        harness.Api.Json($"/job-postings/{Id}/applications?stage=Shortlisted", "[]");

        ToolHarness.Data(await PipelineTools.ListApplicationsAsync(harness.Pipeline, Id, ApplicationStage.Shortlisted, CancellationToken.None));

        Assert.Equal($"/job-postings/{Id}/applications?stage=Shortlisted", Assert.Single(harness.Api.Requests).PathAndQuery);
    }

    [Fact]
    public async Task Screening_runs_of_one_posting_use_its_history()
    {
        var harness = new ToolHarness();
        harness.Api.Json($"/job-postings/{Id}/screening-runs", "[]");

        ToolHarness.Data(await ScreeningTools.ListScreeningRunsAsync(harness.Screening, Id, CancellationToken.None));

        Assert.Equal($"/job-postings/{Id}/screening-runs", Assert.Single(harness.Api.Requests).PathAndQuery);
    }

    [Fact]
    public async Task The_budget_status_is_the_budget_block_of_the_dashboard_only()
    {
        var harness = new ToolHarness();
        harness.Api.Json("/dashboard", """{"budget":{"spentUsd":2.5,"dailyLimitUsd":10.0,"runBudgetUsd":1.0},"pipeline":[{"title":"Backend"}]}""");

        var data = ToolHarness.Data(await ScreeningTools.GetBudgetStatusAsync(harness.Screening, CancellationToken.None));

        Assert.Equal(2.5m, data.GetProperty("spentUsd").GetDecimal());
        Assert.Equal(10.0m, data.GetProperty("dailyLimitUsd").GetDecimal());
        Assert.False(data.TryGetProperty("pipeline", out _));
    }

    [Fact]
    public void The_stages_match_the_pipeline_stages_of_core()
    {
        Assert.Equal(Enum.GetNames<ClippyJobs.Core.Domain.Applications.PipelineStage>(), Enum.GetNames<ApplicationStage>());
    }
}
