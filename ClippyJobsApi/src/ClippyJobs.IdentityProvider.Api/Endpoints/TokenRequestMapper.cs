using ClippyJobs.IdentityProvider.Application.Tokens;
using OpenIddict.Abstractions;

namespace ClippyJobs.IdentityProvider.Api.Endpoints;

public static class TokenRequestMapper
{
    public static TokenRequest Map(OpenIddictRequest request)
    {
        if (request.IsPasswordGrantType())
        {
            return TokenRequest.ForPassword(request.Username!, request.Password!);
        }

        if (request.IsClientCredentialsGrantType())
        {
            return TokenRequest.ForClientCredentials(request.ClientId!);
        }

        throw new InvalidOperationException("The specified grant type is not supported.");
    }
}
