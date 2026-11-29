using ClippyJobs.IdentityProvider.Application.Tokens;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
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

    private static async Task<IResult> HandleAsync(HttpContext context, TokenService tokens)
    {
        var request = context.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("The OpenID Connect request cannot be retrieved.");

        return ToResult(await tokens.IssueAsync(TokenRequestMapper.Map(request), context.RequestAborted));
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
