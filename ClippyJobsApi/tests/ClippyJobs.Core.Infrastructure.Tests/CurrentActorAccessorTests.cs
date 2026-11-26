using System.Security.Claims;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Core.Infrastructure.Auditing;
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

    private static DefaultHttpContext ContextWithRoles(params string[] roles)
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
        Assert.Equal(Actor.Recruiter, ActorFor(ContextWithRoles("Recruiter")));
    }

    [Fact]
    public void Agent_role_maps_to_agent()
    {
        Assert.Equal(Actor.Agent, ActorFor(ContextWithRoles("Agent")));
    }
}
