using System.Text.RegularExpressions;
using ClippyJobs.Api.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ClippyJobs.Api.IntegrationTests;

public enum EndpointAccess
{
    Anonymous,
    Recruiter,
    Agent,
    Auditor,
}

/// <summary>Reads the access rule of every endpoint from its metadata. Anything that is not exactly one allowed rule is a violation.</summary>
public static partial class EndpointPolicyAudit
{
    public sealed record Finding(string Method, string Pattern, EndpointAccess? Access, string? Violation);

    public static IReadOnlyList<Finding> Audit(IEnumerable<Endpoint> endpoints) =>
        [.. endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => !ClippyJobsApiFactory.TestRoutes.Contains(Pattern(endpoint).TrimEnd('/')))
            .SelectMany(endpoint =>
            {
                var (access, violation) = Classify(endpoint);
                var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["(any)"];
                return methods.Select(method => new Finding(method, Pattern(endpoint), access, violation));
            })];

    public static string Pattern(RouteEndpoint endpoint) => endpoint.RoutePattern.RawText ?? string.Empty;

    /// <summary>Replaces every route parameter with a random GUID.</summary>
    public static string Concrete(string pattern) => RouteParameter().Replace(pattern, _ => Guid.NewGuid().ToString());

    private static (EndpointAccess? Access, string? Violation) Classify(RouteEndpoint endpoint)
    {
        var pattern = Pattern(endpoint);
        var anonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
        var policies = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(data => data.Policy).Distinct().ToList();

        if (anonymous && policies.Count > 0)
        {
            return (null, "declares AllowAnonymous and an authorization requirement");
        }

        if (anonymous)
        {
            return IsPublicPath(pattern)
                ? (EndpointAccess.Anonymous, null)
                : (null, "is anonymous but is not /, /health or under /public/");
        }

        return policies switch
        {
            [PolicyNames.Recruiter] => (EndpointAccess.Recruiter, null),
            [PolicyNames.Agent] => (EndpointAccess.Agent, null),
            [PolicyNames.Auditor] => (EndpointAccess.Auditor, null),
            [] => (null, "has no AllowAnonymous and no policy (it would fall back to any authenticated caller)"),
            _ => (null, $"has the policies [{string.Join(", ", policies.Select(policy => policy ?? "<default>"))}] instead of exactly one of Recruiter, Agent and Auditor"),
        };
    }

    private static bool IsPublicPath(string pattern) =>
        pattern is "/" or "/health" || pattern.StartsWith("/public/", StringComparison.Ordinal);

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex RouteParameter();
}
