using System.Security.Cryptography;
using ClippyJobs.IdentityProvider.Api;
using ClippyJobs.TestSupport;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.IdentityProvider.Tests;

public sealed class IdpFactory : WebApplicationFactory<AssemblyMarker>, IAsyncLifetime
{
    public const string Issuer = "http://idp.test/";
    public const string UserLogin = "alice";
    public const string ClientId = "svc-client";
    public const string PublicClient = "browser-app";
    public const string RedirectUri = "https://app.test/auth/callback";

    // The names of the real clients, which are also the audiences their tokens are for: the first takes direct tokens (audience "clippyjobs-api")
    // and makes tokens for the second, the second takes those and makes tokens for the first
    public const string FirstExchangeClient = "clippyjobs-api";
    public const string SecondExchangeClient = "clippyjobs-mcp";
    public const string FirstAudience = FirstExchangeClient;
    public const string SecondAudience = SecondExchangeClient;

    // UserManager applies the default password rules when it creates the user
    public static string UserPassword { get; } = $"Pw1-{Guid.NewGuid():N}";

    public static string ExchangeSecret { get; } = $"secret-{Guid.NewGuid():N}";

    public static string ClientSecret { get; } = $"secret-{Guid.NewGuid():N}";

    public IdpFactory()
    {
        // The IdP refuses plain HTTP
        ClientOptions.BaseAddress = new Uri("https://localhost");
        // The tests look at the redirects and send the cookie themselves: its path is the one behind the reverse proxy
        ClientOptions.AllowAutoRedirect = false;
        ClientOptions.HandleCookies = false;
    }

    public SqlServerFixture Database { get; } = new();

    public string SigningKeyPem { get; } = RSA.Create(2048).ExportPkcs8PrivateKeyPem();

    async Task IAsyncLifetime.InitializeAsync()
    {
        await Database.InitializeAsync();

        await using var scope = Services.CreateAsyncScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>();
        var user = new IdentityUser<Guid>(UserLogin);
        Assert.True((await users.CreateAsync(user, UserPassword)).Succeeded);
        foreach (var role in new[] { "Operator", "Reviewer" })
        {
            Assert.True((await roles.CreateAsync(new IdentityRole<Guid>(role))).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
        }
    }

    Task IAsyncLifetime.DisposeAsync() => Database.DisposeAsync();

    /// <summary>The same database with the login the IdP uses in production.</summary>
    public static string IdpConnection(string administratorConnection) => new SqlConnectionStringBuilder(administratorConnection)
    {
        UserID = "clippyjobs_idp",
        Password = SqlServerFixture.IdpDbPassword,
    }.ConnectionString;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Idp", IdpConnection(Database.ConnectionString));
        builder.UseSetting("Idp:Issuer", Issuer);
        builder.UseSetting("Idp:SigningKeyPem", SigningKeyPem);
        builder.UseSetting("Idp:SignIn:PageUrl", "/login");
        builder.UseSetting("Idp:SignIn:PublicPrefix", "/idp");
        builder.UseSetting("Idp:Clients:0:ClientId", ClientId);
        builder.UseSetting("Idp:Clients:0:ClientSecret", ClientSecret);
        builder.UseSetting("Idp:Clients:0:Roles:0", "Writer");
        // Two clients that exchange tokens, see the constants
        builder.UseSetting("Idp:Clients:1:ClientId", FirstExchangeClient);
        builder.UseSetting("Idp:Clients:1:ClientSecret", ExchangeSecret);
        builder.UseSetting("Idp:Clients:1:Exchange:0:SubjectAudience", "clippyjobs-api");
        builder.UseSetting("Idp:Clients:1:Exchange:0:Audience", SecondAudience);
        builder.UseSetting("Idp:Clients:1:Exchange:0:Scopes:0", "read-second");
        builder.UseSetting("Idp:Clients:1:Exchange:0:LifetimeMinutes", "10");
        builder.UseSetting("Idp:Clients:2:ClientId", SecondExchangeClient);
        builder.UseSetting("Idp:Clients:2:ClientSecret", ExchangeSecret);
        builder.UseSetting("Idp:Clients:2:Exchange:0:SubjectAudience", SecondAudience);
        builder.UseSetting("Idp:Clients:2:Exchange:0:SubjectActor", FirstExchangeClient);
        builder.UseSetting("Idp:Clients:2:Exchange:0:Audience", FirstAudience);
        builder.UseSetting("Idp:Clients:2:Exchange:0:Scopes:0", "read-first");
        builder.UseSetting("Idp:Clients:2:Exchange:0:LifetimeMinutes", "2");
        builder.UseSetting("Idp:Clients:3:ClientId", PublicClient);
        builder.UseSetting("Idp:Clients:3:Public", "true");
        builder.UseSetting("Idp:Clients:3:RedirectUris:0", RedirectUri);
        builder.UseSetting("Idp:Clients:3:RedirectUris:1", "http://localhost:4200/auth/callback");
        builder.UseSetting("RateLimiting:SignIn:TokenLimit", "1000");
        builder.UseSetting("RateLimiting:Token:TokenLimit", "1000");
        builder.UseSetting("RateLimiting:TokenExchange:TokenLimit", "1000");
        builder.UseSetting("Serilog:WriteTo:1:Args:path", Path.Combine(Path.GetTempPath(), "clippyjobs-tests", "idp-.log"));
    }
}
