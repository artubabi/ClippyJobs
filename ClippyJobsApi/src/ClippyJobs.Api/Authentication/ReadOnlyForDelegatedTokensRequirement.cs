using Microsoft.AspNetCore.Authorization;

namespace ClippyJobs.Api.Authentication;

/// <summary>A delegated token (with <c>act</c>) may only read: <c>GET</c> and <c>HEAD</c>. A direct token is not affected.</summary>
public sealed class ReadOnlyForDelegatedTokensRequirement : IAuthorizationRequirement;

public sealed class ReadOnlyForDelegatedTokensHandler : AuthorizationHandler<ReadOnlyForDelegatedTokensRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, ReadOnlyForDelegatedTokensRequirement requirement)
    {
        // Without an HTTP request there is no method to judge, so a delegated token is refused.
        var allowed = !DelegatedToken.IsDelegated(context.User)
            || (context.Resource is HttpContext http && (HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method)));

        if (allowed)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
