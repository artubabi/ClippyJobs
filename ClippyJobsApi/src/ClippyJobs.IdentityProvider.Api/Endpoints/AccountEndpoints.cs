using ClippyJobs.IdentityProvider.Application.Sessions;
using Microsoft.AspNetCore.Authentication;

namespace ClippyJobs.IdentityProvider.Api.Endpoints;

/// <summary>Not a record: a generated ToString would print the password.</summary>
public sealed class SignInRequest
{
    public string? Login { get; init; }

    public string? Password { get; init; }
}

/// <summary>The start and the end of the session of a user in the browser.</summary>
public static class AccountEndpoints
{
    public const string SignInPath = "/account/login";
    public const string SignOutPath = "/account/logout";

    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        // The JSON body is a protection: a form of another site cannot send this content type
        app.MapPost(SignInPath, SignInAsync).AllowAnonymous().RequireRateLimiting(TokenRateLimits.SignIn.Name);
        app.MapPost(SignOutPath, (Delegate)SignOutAsync).AllowAnonymous();
        return app;
    }

    private static async Task<IResult> SignInAsync(SignInRequest request, HttpContext context, UserSessionService sessions)
    {
        // A missing field fails like a wrong password and takes as long
        var session = await sessions.SignInAsync(request.Login ?? string.Empty, request.Password ?? string.Empty, context.RequestAborted);
        if (session is null)
        {
            return Results.Problem("The credentials are invalid.", statusCode: StatusCodes.Status401Unauthorized);
        }

        await context.StartSessionAsync(session);
        return Results.NoContent();
    }

    private static async Task<IResult> SignOutAsync(HttpContext context)
    {
        // The browser sends the cookie only for requests of its own site, so another site cannot sign the user out
        if (context.Request.Cookies.ContainsKey(SessionSetup.CookieName))
        {
            await context.SignOutAsync(SessionSetup.Scheme);
        }

        return Results.NoContent();
    }
}
