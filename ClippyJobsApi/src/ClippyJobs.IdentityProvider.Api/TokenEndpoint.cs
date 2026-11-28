using ClippyJobs.IdentityProvider.Application.Authentication;
using ClippyJobs.IdentityProvider.Application.Clients;
using ClippyJobs.IdentityProvider.Application.Tokens;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ClippyJobs.IdentityProvider.Api;

public static class TokenEndpoint
{
    private const string InvalidCredentialsMessage = "The credentials are invalid.";

    public static async Task<IResult> HandleAsync(
        HttpContext context,
        UserAuthenticationService authentication,
        ClientTokenService clients,
        TokenGrantFactory grantFactory)
    {
        var request = context.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("The OpenID Connect request cannot be retrieved.");

        if (request.IsPasswordGrantType())
        {
            var user = await authentication.AuthenticateAsync(request.Username!, request.Password!, context.RequestAborted);
            return user is null ? InvalidGrant() : SignIn(grantFactory.ForUser(user));
        }

        if (request.IsClientCredentialsGrantType())
        {
            var roles = await clients.GetRolesAsync(request.ClientId!, context.RequestAborted);
            return SignIn(grantFactory.ForClient(request.ClientId!, roles));
        }

        throw new InvalidOperationException("The specified grant type is not supported.");
    }

    private static IResult SignIn(TokenGrant grant) =>
        Results.SignIn(TokenPrincipal.Create(grant), authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

    private static IResult InvalidGrant() => Results.Forbid(
        new AuthenticationProperties(new Dictionary<string, string?>
        {
            [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidGrant,
            [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = InvalidCredentialsMessage,
        }),
        [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
}
