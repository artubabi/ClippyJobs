using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ClippyJobs.Api.Authentication;

namespace ClippyJobs.Api.IntegrationTests;

[Collection(ApiHostDefinition.Name)]
public class AuthorizationTests(ClippyJobsApiFactory factory)
{
    private const string? NoToken = null;

    private HttpClient CreateClient(string? token)
    {
        var client = factory.CreateClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return client;
    }

    public static TheoryData<string, string?, HttpStatusCode> PolicyMatrix => new()
    {
        { "/me", NoToken, HttpStatusCode.Unauthorized },
        { "/me", TestTokens.Create([PolicyNames.Recruiter]), HttpStatusCode.OK },
        { "/me", TestTokens.Create([PolicyNames.Agent]), HttpStatusCode.Forbidden },
        { "/agent/test", NoToken, HttpStatusCode.Unauthorized },
        { "/agent/test", TestTokens.Create([PolicyNames.Agent]), HttpStatusCode.OK },
        { "/agent/test", TestTokens.Create([PolicyNames.Recruiter]), HttpStatusCode.Forbidden },
        { "/test-recruiter/", NoToken, HttpStatusCode.Unauthorized },
        { "/test-recruiter/", TestTokens.Create([PolicyNames.Recruiter]), HttpStatusCode.OK },
        { "/test-recruiter/", TestTokens.Create([PolicyNames.Agent]), HttpStatusCode.Forbidden },
        { "/public/test", NoToken, HttpStatusCode.OK },
        { "/public/test", TestTokens.Create([PolicyNames.Agent]), HttpStatusCode.OK },
        { "/", NoToken, HttpStatusCode.OK },
        { "/health", NoToken, HttpStatusCode.OK },
        { "/test-fallback", NoToken, HttpStatusCode.Unauthorized },
        { "/test-fallback", TestTokens.Create(["SomeOtherRole"]), HttpStatusCode.OK },
    };

    [Theory]
    [MemberData(nameof(PolicyMatrix))]
    public async Task Enforces_the_policy_matrix(string path, string? token, HttpStatusCode expected)
    {
        using var client = CreateClient(token);

        using var response = await client.GetAsync(path, CancellationToken.None);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Me_returns_the_roles_of_the_token()
    {
        using var client = CreateClient(TestTokens.Create([PolicyNames.Recruiter, "Extra"]));

        using var response = await client.GetAsync("/me", CancellationToken.None);

        using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(CancellationToken.None), cancellationToken: CancellationToken.None);
        var roles = body.RootElement.GetProperty("roles").EnumerateArray().Select(role => role.GetString()).ToList();
        Assert.Equal([PolicyNames.Recruiter, "Extra"], roles);
    }

    [Fact]
    public async Task Missing_token_returns_problem_details_with_auth_code()
    {
        using var client = CreateClient(NoToken);

        using var response = await client.GetAsync("/me", CancellationToken.None);

        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(CancellationToken.None), cancellationToken: CancellationToken.None);
        Assert.Equal("auth.unauthenticated", body.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Wrong_role_returns_problem_details_with_forbidden_code()
    {
        using var client = CreateClient(TestTokens.Create([PolicyNames.Agent]));

        using var response = await client.GetAsync("/me", CancellationToken.None);

        using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(CancellationToken.None), cancellationToken: CancellationToken.None);
        Assert.Equal("auth.forbidden", body.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_token_that_has_just_expired_is_rejected()
    {
        using var client = CreateClient(TestTokens.Create([PolicyNames.Recruiter], lifetime: TimeSpan.FromSeconds(-30)));

        using var response = await client.GetAsync("/me", CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Token_signed_with_an_unknown_key_is_rejected()
    {
        using var client = CreateClient("eyJhbGciOiJSUzI1NiJ9.eyJyb2xlIjoiUmVjcnVpdGVyIn0.invalid");

        using var response = await client.GetAsync("/me", CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
