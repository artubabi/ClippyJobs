using System.Security.Claims;
using ClippyJobs.IdentityProvider.Api.Endpoints;
using ClippyJobs.IdentityProvider.Application.Tokens;
using Microsoft.AspNetCore.Http.HttpResults;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ClippyJobs.IdentityProvider.Tests;

public class TokenEndpointsTests
{
    [Fact]
    public void A_password_request_maps_to_a_password_token_request()
    {
        var password = $"pw-{Guid.NewGuid():N}";

        var request = TokenRequestMapper.Map(new OpenIddictRequest { GrantType = GrantTypes.Password, Username = "alice", Password = password });

        Assert.Equal(TokenRequest.ForPassword("alice", password), request);
    }

    [Fact]
    public void A_password_request_with_one_resource_carries_it()
    {
        var request = TokenRequestMapper.Map(new OpenIddictRequest { GrantType = GrantTypes.Password, Username = "alice", Password = "pw", Resources = ["http://r.test/x"] });

        Assert.Equal("http://r.test/x", request.Resource);
    }

    [Fact]
    public void A_password_request_with_two_resources_matches_none()
    {
        var request = TokenRequestMapper.Map(new OpenIddictRequest { GrantType = GrantTypes.Password, Username = "alice", Password = "pw", Resources = ["http://r.test/x", "http://r.test/y"] });

        Assert.Equal(string.Empty, request.Resource);
    }

    [Fact]
    public void A_client_credentials_request_maps_to_a_client_token_request()
    {
        var request = TokenRequestMapper.Map(new OpenIddictRequest { GrantType = GrantTypes.ClientCredentials, ClientId = "svc" });

        Assert.Equal(TokenRequest.ForClientCredentials("svc"), request);
    }

    [Fact]
    public void Another_grant_type_is_not_supported()
    {
        Assert.Throws<InvalidOperationException>(() => TokenRequestMapper.Map(new OpenIddictRequest { GrantType = GrantTypes.AuthorizationCode }));
    }

    [Fact]
    public void A_granted_result_signs_in_the_principal_with_the_openiddict_scheme()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity());

        var result = Assert.IsType<SignInHttpResult>(TokenEndpoints.ToResult(new TokenResult.Granted(principal)));

        Assert.Same(principal, result.Principal);
        Assert.Equal(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, result.AuthenticationScheme);
    }

    [Fact]
    public void An_invalid_grant_forbids_with_the_invalid_grant_error_and_the_generic_message()
    {
        var result = Assert.IsType<ForbidHttpResult>(TokenEndpoints.ToResult(new TokenResult.InvalidGrant()));

        Assert.Equal([OpenIddictServerAspNetCoreDefaults.AuthenticationScheme], result.AuthenticationSchemes);
        Assert.Equal(Errors.InvalidGrant, result.Properties!.Items[OpenIddictServerAspNetCoreConstants.Properties.Error]);
        Assert.Equal("The credentials are invalid.", result.Properties.Items[OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription]);
    }
}
