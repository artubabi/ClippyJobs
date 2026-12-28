using ClippyJobs.Core.Domain.Auditing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace ClippyJobs.Core.Infrastructure.Auditing;

public sealed class CurrentActorAccessor(IHttpContextAccessor httpContextAccessor) : ICurrentActorAccessor
{
    public const string RecruiterRole = "Recruiter";
    public const string AgentRole = "Agent";
    public const string AuditorRole = "Auditor";

    public Actor Current => httpContextAccessor.HttpContext switch
    {
        null => Actor.System,
        var context when context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null => Actor.Candidate,
        var context when context.User.IsInRole(RecruiterRole) => Actor.Recruiter,
        var context when context.User.IsInRole(AgentRole) => Actor.Agent,
        var context when context.User.IsInRole(AuditorRole) => Actor.Auditor,
        _ => Actor.Candidate,
    };
}
