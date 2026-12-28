using ClippyJobs.IdentityProvider.Infrastructure.Provisioning;

namespace ClippyJobs.IdentityProvider.Tests;

public class ClientOptionsTests
{
    private const string Callback = "https://app.test/auth/callback";

    private static IdpClientOptions Public(IEnumerable<string> redirectUris) => new() { ClientId = "app", Public = true, RedirectUris = [.. redirectUris] };

    [Fact]
    public void A_public_client_has_redirect_addresses_and_no_secret()
    {
        var client = Public([Callback, "http://localhost:4200/auth/callback"]).ToClient();

        Assert.True(client.IsPublic);
        Assert.Null(client.ClientSecret);
        Assert.Equal([Callback, "http://localhost:4200/auth/callback"], client.RedirectUris.Select(uri => uri.OriginalString));
    }

    [Fact]
    public void A_confidential_client_has_a_secret_and_no_redirect_address()
    {
        var client = new IdpClientOptions { ClientId = "svc", ClientSecret = "secret", Roles = ["Writer"] }.ToClient();

        Assert.False(client.IsPublic);
        Assert.Empty(client.RedirectUris);
        Assert.Equal(["Writer"], client.Roles);
    }

    public static TheoryData<string, IdpClientOptions> Refused()
    {
        var withSecret = Public([Callback]);
        withSecret.ClientSecret = "secret-value";
        var withRole = Public([Callback]);
        withRole.Roles = ["Writer"];
        var withExchange = Public([Callback]);
        withExchange.Exchange = [new IdpExchangeOptions()];
        return new()
        {
            { "public with a secret", withSecret },
            { "public with a role", withRole },
            { "public with an exchange rule", withExchange },
            { "public without an address", Public([]) },
            { "public with a relative address", Public(["/auth/callback"]) },
            { "public with a script address", Public(["javascript:alert(1)"]) },
            { "public with a fragment", Public([Callback + "#x"]) },
            { "public with one wrong address", Public([Callback, ""]) },
            { "confidential without a secret", new IdpClientOptions { ClientId = "svc" } },
            { "confidential with an address", new IdpClientOptions { ClientId = "svc", ClientSecret = "secret-value", RedirectUris = [Callback] } },
        };
    }

    [Theory]
    [MemberData(nameof(Refused))]
    public void An_incomplete_or_mixed_client_is_a_configuration_error_that_names_the_client_but_not_the_secret(string _, IdpClientOptions options)
    {
        var error = Assert.Throws<InvalidOperationException>(options.ToClient);

        Assert.Contains($"'{options.ClientId}'", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-value", error.Message, StringComparison.Ordinal);
    }
}
