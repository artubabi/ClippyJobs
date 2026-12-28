using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClippyJobs.Api.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.Api.IntegrationTests;

/// <summary>
/// Task 17 (QS-2, QS-8): every mapped endpoint has exactly one access rule and answers anonymous, recruiter, agent and auditor callers accordingly.
/// A new endpoint without a policy fails here.
/// </summary>
[Collection(ApiHostDefinition.Name)]
public class AuthorizationMatrixTests(ClippyJobsApiFactory factory)
{
    private IReadOnlyList<EndpointPolicyAudit.Finding> AuditMappedEndpoints()
    {
        _ = factory.Server; // starts the host, so the endpoint data source is populated
        return EndpointPolicyAudit.Audit(factory.Services.GetRequiredService<EndpointDataSource>().Endpoints);
    }

    [Fact]
    public void Every_mapped_endpoint_declares_exactly_one_allowed_access_rule()
    {
        var findings = AuditMappedEndpoints();

        Assert.Empty(findings.Where(finding => finding.Violation is not null).Select(finding => $"{finding.Method} {finding.Pattern} {finding.Violation}"));
        Assert.Contains(findings, finding => finding.Pattern == "/agent/runs/{runId:guid}/assessments" && finding.Access == EndpointAccess.Agent);
        Assert.Contains(findings, finding => finding.Pattern == "/applications/{id:guid}/reject" && finding.Access == EndpointAccess.Recruiter);
        Assert.Contains(findings, finding => finding.Pattern == "/applications/{id:guid}/unshortlist" && finding.Access == EndpointAccess.Recruiter);
        Assert.Contains(findings, finding => finding.Pattern == "/dashboard" && finding.Access == EndpointAccess.Recruiter);
        Assert.Contains(findings, finding => finding.Pattern == "/agent-status" && finding.Access == EndpointAccess.Recruiter);
        Assert.Contains(findings, finding => finding.Pattern == "/assistant/chat" && finding.Access == EndpointAccess.Recruiter);
        Assert.Contains(findings, finding => finding.Pattern == "/job-postings/{id:guid}/fairness-audits" && finding.Access == EndpointAccess.Auditor);
        Assert.Contains(findings, finding => finding.Pattern == "/fairness-audits/{id:guid}/cancel" && finding.Access == EndpointAccess.Auditor);
        Assert.All(findings.Where(finding => finding.Pattern.Contains("fairness", StringComparison.Ordinal)), finding => Assert.Equal(EndpointAccess.Auditor, finding.Access));
        Assert.Contains(findings, finding => finding.Pattern == "/public/cvs" && finding.Access == EndpointAccess.Anonymous);
        Assert.Contains(findings, finding => finding.Pattern == "/health" && finding.Access == EndpointAccess.Anonymous);
    }

    [Fact]
    public async Task Every_endpoint_answers_every_caller_as_its_policy_demands()
    {
        var findings = AuditMappedEndpoints();
        Assert.True(findings.Count > 30, "the audit found suspiciously few endpoints");
        var failures = new List<string>();

        foreach (var finding in findings)
        {
            foreach (var (caller, token) in Callers())
            {
                var expected = Expectation(finding.Access!.Value, caller);
                var status = await CallAsync(finding, token);
                var allowed = expected == Expect.Allowed;

                var correct = allowed
                    ? status is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests) && (int)status < 500
                    : status == (expected == Expect.Unauthenticated ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden);
                if (!correct)
                {
                    failures.Add($"{finding.Method} {finding.Pattern} as {caller}: expected {expected}, got {(int)status}");
                }
            }
        }

        Assert.Empty(failures);
    }

    [Theory]
    [InlineData(EndpointAccess.Recruiter, PolicyNames.Recruiter, 20)]
    [InlineData(EndpointAccess.Auditor, PolicyNames.Auditor, 5)]
    public async Task A_delegated_token_may_only_read_on_every_endpoint_of_its_role(EndpointAccess access, string role, int atLeast)
    {
        var endpoints = AuditMappedEndpoints().Where(finding => finding.Access == access).ToList();
        Assert.True(endpoints.Count > atLeast, "the audit found suspiciously few endpoints");
        var delegated = TestTokens.Create([role], actor: "clippyjobs-api");
        var failures = new List<string>();

        foreach (var finding in endpoints)
        {
            var isRead = finding.Method is "GET" or "HEAD" or "(any)";
            var status = await CallAsync(finding, delegated);

            var correct = isRead
                ? status is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) && (int)status < 500
                : status == HttpStatusCode.Forbidden;
            if (!correct)
            {
                failures.Add($"{finding.Method} {finding.Pattern} with a delegated token: expected {(isRead ? "allowed" : "403")}, got {(int)status}");
            }
        }

        Assert.Empty(failures);
    }

    [Theory]
    [InlineData("/secret", false, 0, "no AllowAnonymous and no policy")]
    [InlineData("/secret", true, 0, "not /, /health or under /public/")]
    [InlineData("/public/x", true, 1, "AllowAnonymous and an authorization requirement")]
    [InlineData("/secret", false, 2, "instead of exactly one of Recruiter, Agent and Auditor")]
    [InlineData("/secret", false, 3, "instead of exactly one of Recruiter, Agent and Auditor")]
    public void The_audit_rejects_endpoints_with_a_missing_or_wrong_rule(string pattern, bool anonymous, int policyCase, string expected)
    {
        var builder = new RouteEndpointBuilder(_ => Task.CompletedTask, RoutePatternFactory.Parse(pattern), 0);
        builder.Metadata.Add(new HttpMethodMetadata(["GET"]));
        if (anonymous)
        {
            builder.Metadata.Add(new AllowAnonymousAttribute());
        }

        switch (policyCase)
        {
            case 1:
                builder.Metadata.Add(new AuthorizeAttribute(PolicyNames.Recruiter));
                break;
            case 2:
                builder.Metadata.Add(new AuthorizeAttribute());
                break;
            case 3:
                builder.Metadata.Add(new AuthorizeAttribute(PolicyNames.Recruiter));
                builder.Metadata.Add(new AuthorizeAttribute(PolicyNames.Agent));
                break;
        }

        var finding = Assert.Single(EndpointPolicyAudit.Audit([builder.Build()]));

        Assert.Contains(expected, finding.Violation, StringComparison.Ordinal);
    }

    [Fact]
    public void The_audit_accepts_the_four_allowed_rules()
    {
        Endpoint Build(string pattern, IReadOnlyList<object> metadata)
        {
            var builder = new RouteEndpointBuilder(_ => Task.CompletedTask, RoutePatternFactory.Parse(pattern), 0);
            foreach (var item in metadata)
            {
                builder.Metadata.Add(item);
            }

            return builder.Build();
        }

        var findings = EndpointPolicyAudit.Audit(
        [
            Build("/health", [new AllowAnonymousAttribute()]),
            Build("/x", [new AuthorizeAttribute(PolicyNames.Recruiter)]),
            Build("/y", [new AuthorizeAttribute(PolicyNames.Agent)]),
            Build("/z", [new AuthorizeAttribute(PolicyNames.Auditor)]),
        ]);

        Assert.All(findings, finding => Assert.Null(finding.Violation));
        Assert.Equal([EndpointAccess.Anonymous, EndpointAccess.Recruiter, EndpointAccess.Agent, EndpointAccess.Auditor], findings.Select(finding => finding.Access!.Value));
    }

    private enum Expect
    {
        Allowed,
        Unauthenticated,
        Forbidden,
    }

    private static IEnumerable<(string Caller, string? Token)> Callers()
    {
        yield return ("anonymous", null);
        yield return (PolicyNames.Recruiter, TestTokens.Create([PolicyNames.Recruiter]));
        yield return (PolicyNames.Agent, TestTokens.Create([PolicyNames.Agent]));
        yield return (PolicyNames.Auditor, TestTokens.Create([PolicyNames.Auditor]));
    }

    private static Expect Expectation(EndpointAccess access, string caller) => (access, caller) switch
    {
        (EndpointAccess.Anonymous, _) => Expect.Allowed,
        (_, "anonymous") => Expect.Unauthenticated,
        (EndpointAccess.Recruiter, PolicyNames.Recruiter) => Expect.Allowed,
        (EndpointAccess.Agent, PolicyNames.Agent) => Expect.Allowed,
        (EndpointAccess.Auditor, PolicyNames.Auditor) => Expect.Allowed,
        _ => Expect.Forbidden,
    };

    private async Task<HttpStatusCode> CallAsync(EndpointPolicyAudit.Finding finding, string? token)
    {
        using var client = factory.CreateClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var request = new HttpRequestMessage(new HttpMethod(finding.Method == "(any)" ? "GET" : finding.Method), EndpointPolicyAudit.Concrete(finding.Pattern));
        if (finding.Method is "POST" or "PUT" or "PATCH")
        {
            request.Content = JsonContent.Create(new { });
        }

        using var response = await client.SendAsync(request, CancellationToken.None);
        return response.StatusCode;
    }
}
