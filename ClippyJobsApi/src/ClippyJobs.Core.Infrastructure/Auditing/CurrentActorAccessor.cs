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
        // A user may have several roles, so an endpoint of the auditor decides before the order of the roles does.
        var context when IsAuditorEndpoint(context) && context.User.IsInRole(AuditorRole) => Actor.Auditor,
        var context when context.User.IsInRole(RecruiterRole) => Actor.Recruiter,
        var context when context.User.IsInRole(AgentRole) => Actor.Agent,
        var context when context.User.IsInRole(AuditorRole) => Actor.Auditor,
        _ => Actor.Candidate,
    };

    // The policies of the API carry the names of the roles.
    private static bool IsAuditorEndpoint(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<IAuthorizeData>()?.Policy == AuditorRole;
}
