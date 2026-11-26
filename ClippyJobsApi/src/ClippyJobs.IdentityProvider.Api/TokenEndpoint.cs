using ClippyJobs.IdentityProvider.Infrastructure.Provisioning;
using ClippyJobs.IdentityProvider.Infrastructure.Tokens;
using ClippyJobs.IdentityProvider.Infrastructure.Users;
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
        UserCredentialValidator credentialValidator,
        ClientRoles clientRoles,
        TokenClaimsFactory claimsFactory)
    {
        var request = context.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("The OpenID Connect request cannot be retrieved.");

        if (request.IsPasswordGrantType())
        {
            var user = await credentialValidator.ValidateAsync(request.Username!, request.Password!, context.RequestAborted);
            return user is null ? InvalidGrant() : SignIn(claimsFactory.ForUser(user));
        }

        if (request.IsClientCredentialsGrantType())
        {
            var roles = await clientRoles.GetAsync(request.ClientId!, context.RequestAborted);
            return SignIn(claimsFactory.ForClient(request.ClientId!, roles));
        }

        throw new InvalidOperationException("The specified grant type is not supported.");
    }

    private static IResult SignIn(System.Security.Claims.ClaimsPrincipal principal) =>
        Results.SignIn(principal, authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

    private static IResult InvalidGrant() => Results.Forbid(
        new AuthenticationProperties(new Dictionary<string, string?>
        {
            [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidGrant,
            [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = InvalidCredentialsMessage,
        }),
        [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
}
