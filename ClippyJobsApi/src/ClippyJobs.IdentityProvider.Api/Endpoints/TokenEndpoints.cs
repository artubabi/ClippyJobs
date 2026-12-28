using System.Globalization;
using System.Security.Claims;
using ClippyJobs.IdentityProvider.Application.Sessions;
using ClippyJobs.IdentityProvider.Application.Tokens;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ClippyJobs.IdentityProvider.Api.Endpoints;

public static class TokenEndpoints
{
    public const string RateLimitPolicy = "Token";

    private const string InvalidCredentialsMessage = "The credentials are invalid.";

    public static IEndpointRouteBuilder MapTokenEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(OpenIddictSetup.TokenEndpointPath, HandleAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicy);
        return app;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, TokenService tokens, UserSessionService sessions)
    {
        var request = context.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("The OpenID Connect request cannot be retrieved.");

        // OpenIddict has already validated the code (client, redirect address, verifier, first use) or the subject token of an exchange
        // (signature, issuer, lifetime) before this endpoint runs, and gives its principal here
        var presented = request.IsAuthorizationCodeGrantType() || request.IsTokenExchangeGrantType()
            ? (await context.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme)).Principal
            : null;

        if (request.IsAuthorizationCodeGrantType())
        {
            return ToResult(Redeem(presented ?? throw new InvalidOperationException("The principal of the code is missing."), sessions));
        }

        return ToResult(await tokens.IssueAsync(TokenRequestMapper.Map(request, presented), context.RequestAborted));
    }

    /// <summary>The lifetime counts from now, not from the time the code was made, so that the token ends with the session.</summary>
    private static TokenResult Redeem(ClaimsPrincipal principal, UserSessionService sessions)
    {
        var sessionEnd = DateTimeOffset.FromUnixTimeSeconds(long.Parse(principal.GetClaim(AuthorizationEndpoints.SessionEndClaim)!, CultureInfo.InvariantCulture));
        return sessions.RestOf(sessionEnd) is { } rest
            ? new TokenResult.Granted(principal.SetAccessTokenLifetime(rest))
            : new TokenResult.InvalidGrant();
    }

    public static IResult ToResult(TokenResult result) => result switch
    {
        TokenResult.Granted granted => Results.SignIn(granted.Principal, authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme),
        _ => Results.Forbid(
            new AuthenticationProperties(new Dictionary<string, string?>
            {
                [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidGrant,
                [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = InvalidCredentialsMessage,
            }),
            [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]),
    };
}
