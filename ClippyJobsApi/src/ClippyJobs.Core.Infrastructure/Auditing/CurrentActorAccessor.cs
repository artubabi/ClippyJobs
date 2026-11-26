using ClippyJobs.Core.Domain.Auditing;
using Microsoft.AspNetCore.Http;

namespace ClippyJobs.Core.Infrastructure.Auditing;

public sealed class CurrentActorAccessor(IHttpContextAccessor httpContextAccessor) : ICurrentActorAccessor
{
    public const string RecruiterRole = "Recruiter";
    public const string AgentRole = "Agent";

    public Actor Current => httpContextAccessor.HttpContext switch
    {
        null => Actor.System,
        var context when context.User.IsInRole(RecruiterRole) => Actor.Recruiter,
        var context when context.User.IsInRole(AgentRole) => Actor.Agent,
        _ => Actor.Candidate,
    };
}
