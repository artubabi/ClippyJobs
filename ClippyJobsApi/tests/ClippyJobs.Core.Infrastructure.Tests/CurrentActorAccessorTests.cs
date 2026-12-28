using System.Security.Claims;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Core.Infrastructure.Auditing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace ClippyJobs.Core.Infrastructure.Tests;

public class CurrentActorAccessorTests
{
    private sealed class FakeHttpContextAccessor(HttpContext? httpContext) : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; } = httpContext;
    }

    private static Actor ActorFor(HttpContext? context) =>
        new CurrentActorAccessor(new FakeHttpContextAccessor(context)).Current;

    private static DefaultHttpContext ContextWithRoles(IReadOnlyList<string> roles)
    {
        var identity = new ClaimsIdentity(roles.Select(r => new Claim(ClaimTypes.Role, r)), "test");
        return new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
    }

    [Fact]
    public void Without_http_context_the_actor_is_system()
    {
        Assert.Equal(Actor.System, ActorFor(null));
    }

    [Fact]
    public void Anonymous_request_is_a_candidate()
    {
        Assert.Equal(Actor.Candidate, ActorFor(new DefaultHttpContext()));
    }

    [Fact]
    public void Recruiter_role_maps_to_recruiter()
    {
        Assert.Equal(Actor.Recruiter, ActorFor(ContextWithRoles(["Recruiter"])));
    }

    [Fact]
    public void Agent_role_maps_to_agent()
    {
        Assert.Equal(Actor.Agent, ActorFor(ContextWithRoles(["Agent"])));
    }

    [Fact]
    public void Auditor_role_maps_to_auditor()
    {
        Assert.Equal(Actor.Auditor, ActorFor(ContextWithRoles(["Auditor"])));
    }

    private static DefaultHttpContext AnonymousEndpointContext(IReadOnlyList<string> roles)
    {
        var context = ContextWithRoles(roles);
        context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new AllowAnonymousAttribute()), "public"));
        return context;
    }

    public static TheoryData<string[]> TokenRoles =>
    [
        ["Recruiter"],
        ["Agent"],
        ["Auditor"],
        ["Recruiter", "Agent"],
    ];

    [Theory]
    [MemberData(nameof(TokenRoles))]
    public void On_an_anonymous_endpoint_the_actor_is_a_candidate_even_when_a_token_is_sent(string[] roles)
    {
        Assert.Equal(Actor.Candidate, ActorFor(AnonymousEndpointContext(roles)));
    }

    [Fact]
    public void On_a_protected_endpoint_the_roles_still_decide()
    {
        var context = ContextWithRoles(["Recruiter"]);
        context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new AuthorizeAttribute()), "private"));

        Assert.Equal(Actor.Recruiter, ActorFor(context));
    }

    [Theory]
    [InlineData("Auditor", Actor.Auditor)]
    [InlineData("Recruiter", Actor.Recruiter)]
    public void With_both_roles_the_policy_of_the_endpoint_decides(string policy, Actor expected)
    {
        var context = ContextWithRoles(["Recruiter", "Auditor"]);
        context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new AuthorizeAttribute(policy)), "private"));

        Assert.Equal(expected, ActorFor(context));
    }
}
