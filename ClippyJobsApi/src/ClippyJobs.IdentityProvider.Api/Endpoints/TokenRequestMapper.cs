using System.Security.Claims;
using ClippyJobs.IdentityProvider.Application.Tokens;
using ClippyJobs.IdentityProvider.Infrastructure.Tokens;
using OpenIddict.Abstractions;

namespace ClippyJobs.IdentityProvider.Api.Endpoints;

public static class TokenRequestMapper
{
    /// <param name="subject">For the token exchange grant: the principal of the subject token, which OpenIddict has validated before the endpoint runs.</param>
    public static TokenRequest Map(OpenIddictRequest request, ClaimsPrincipal? subject = null)
    {
        if (request.IsPasswordGrantType())
        {
            // More than one resource is not supported: it matches no configured resource
            return TokenRequest.ForPassword(
                request.Username!,
                request.Password!,
                request.Resources is { Length: > 1 } ? string.Empty : request.Resources?.SingleOrDefault());
        }

        if (request.IsClientCredentialsGrantType())
        {
            return TokenRequest.ForClientCredentials(request.ClientId!);
        }

        if (request.IsTokenExchangeGrantType())
        {
            return TokenRequest.ForTokenExchange(
                request.ClientId!,
                SubjectFrom(subject ?? throw new InvalidOperationException("The subject token principal is missing.")),
                // More than one audience is not supported: it matches no rule
                request.Audiences is { Length: > 1 } ? string.Empty : request.Audiences?.SingleOrDefault(),
                request.GetScopes().ToList());
        }

        throw new InvalidOperationException("The specified grant type is not supported.");
    }

    private static SubjectToken SubjectFrom(ClaimsPrincipal principal) => new(
        principal.GetClaim(OpenIddictConstants.Claims.Subject) ?? throw new InvalidOperationException("The subject token has no subject."),
        [.. principal.GetClaims(OpenIddictConstants.Claims.Role)],
        [.. principal.GetAudiences()],
        principal.GetExpirationDate() ?? throw new InvalidOperationException("The subject token has no expiry."),
        ActorOf(principal));

    private static string? ActorOf(ClaimsPrincipal principal)
    {
        var claim = principal.FindFirst(OpenIddictTokenPrincipalFactory.ActorClaim);
        if (claim is null)
        {
            return null;
        }

        // The claim is a JSON object {"sub": "<client>"}; an unreadable one still counts as delegated, so it matches no rule
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(claim.Value);
            return document.RootElement.TryGetProperty(OpenIddictConstants.Claims.Subject, out var actor) ? actor.GetString() ?? string.Empty : string.Empty;
        }
        catch (System.Text.Json.JsonException)
        {
            return string.Empty;
        }
    }
}
