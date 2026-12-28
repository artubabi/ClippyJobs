using ClippyJobs.IdentityProvider.Application.Sessions;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;

namespace ClippyJobs.IdentityProvider.Api.Endpoints;

public static class AuthorizationEndpoints
{
    /// <summary>The end of the session in Unix seconds. It has no destination, so it is only in the code and never in a token.</summary>
    public const string SessionEndClaim = "session_end";

    public static IEndpointRouteBuilder MapAuthorizationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(OpenIddictSetup.AuthorizationEndpointPath, AuthorizeAsync).AllowAnonymous();
        return app;
    }

    /// <summary>OpenIddict has already checked the client, the redirect address and the code challenge, and issues the code for the principal.</summary>
    private static async Task<IResult> AuthorizeAsync(HttpContext context, UserSessionService sessions, IOptions<SignInOptions> signIn) =>
        await context.ReadSessionAsync() is { } session && sessions.Authorize(session) is { } principal
            ? Results.SignIn(principal.SetClaim(SessionEndClaim, session.ExpiresAt.ToUnixTimeSeconds()), authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme)
            : Results.Redirect(signIn.Value.PageFor(context.Request));
}
