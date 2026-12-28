using ClippyJobs.IdentityProvider.Api;
using ClippyJobs.IdentityProvider.Api.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.IdentityProvider.Tests;

[Collection(IdpHostDefinition.Name)]
public class TokenEndpointMetadataTests(IdpFactory factory)
{
    [Theory]
    [InlineData(OpenIddictSetup.TokenEndpointPath, "Token")]
    [InlineData(AccountEndpoints.SignInPath, "SignIn")]
    [InlineData(AccountEndpoints.SignOutPath, null)]
    [InlineData(OpenIddictSetup.AuthorizationEndpointPath, null)]
    public void Every_endpoint_declares_anonymous_access_and_those_with_a_secret_their_rate_limit(string path, string? policy)
    {
        var endpoint = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Single(route => route.RoutePattern.RawText == path);

        Assert.NotNull(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
        Assert.Equal(policy, endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName);
    }
}
