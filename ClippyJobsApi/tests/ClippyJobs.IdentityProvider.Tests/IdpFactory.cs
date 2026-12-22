using System.Security.Cryptography;
using ClippyJobs.IdentityProvider.Api;
using ClippyJobs.TestSupport;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;

namespace ClippyJobs.IdentityProvider.Tests;

public sealed class IdpFactory : WebApplicationFactory<AssemblyMarker>, IAsyncLifetime
{
    public const string Issuer = "http://idp.test/";
    public const string UserLogin = "alice";
    public const string ClientId = "svc-client";

    // The names of the real clients, which are also the audiences their tokens are for: the first takes direct tokens (audience "clippyjobs-api")
    // and makes tokens for the second, the second takes those and makes tokens for the first
    public const string ResourceUri = "http://resource.test/api";
    public const string ResourceAudience = SecondAudience;
    public const string FirstExchangeClient = "clippyjobs-api";
    public const string SecondExchangeClient = "clippyjobs-mcp";
    public const string FirstAudience = FirstExchangeClient;
    public const string SecondAudience = SecondExchangeClient;

    public static string UserPassword { get; } = $"pw-{Guid.NewGuid():N}";

    public static string ExchangeSecret { get; } = $"secret-{Guid.NewGuid():N}";

    public static string ClientSecret { get; } = $"secret-{Guid.NewGuid():N}";

    public SqlServerFixture Database { get; } = new();

    public string SigningKeyPem { get; } = RSA.Create(2048).ExportPkcs8PrivateKeyPem();

    public string UserPasswordHash { get; } = new PasswordHasher<object>().HashPassword(new object(), UserPassword);

    Task IAsyncLifetime.InitializeAsync() => Database.InitializeAsync();

    Task IAsyncLifetime.DisposeAsync() => Database.DisposeAsync();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var idpConnection = new SqlConnectionStringBuilder(Database.ConnectionString)
        {
            UserID = "clippyjobs_idp",
            Password = SqlServerFixture.IdpDbPassword,
        }.ConnectionString;

        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Idp", idpConnection);
        builder.UseSetting("Idp:Issuer", Issuer);
        builder.UseSetting("Idp:SigningKeyPem", SigningKeyPem);
        builder.UseSetting("Idp:Users:0:Login", UserLogin);
        builder.UseSetting("Idp:Users:0:PasswordHash", UserPasswordHash);
        builder.UseSetting("Idp:Users:0:Roles:0", "Operator");
        builder.UseSetting("Idp:Users:0:Roles:1", "Reviewer");
        builder.UseSetting("Idp:Token:Resources:0:Uri", ResourceUri);
        builder.UseSetting("Idp:Token:Resources:0:Audience", ResourceAudience);
        builder.UseSetting("Idp:Token:Resources:0:Scopes:0", "read-resource");
        builder.UseSetting("Idp:Token:Resources:0:LifetimeMinutes", "7");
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
        builder.UseSetting("Idp:Clients:2:Exchange:1:SubjectAudience", SecondAudience);
        builder.UseSetting("Idp:Clients:2:Exchange:1:Audience", FirstAudience);
        builder.UseSetting("Idp:Clients:2:Exchange:1:Scopes:0", "read-first");
        builder.UseSetting("Idp:Clients:2:Exchange:1:LifetimeMinutes", "2");
        builder.UseSetting("RateLimiting:Token:TokenLimit", "1000");
        builder.UseSetting("RateLimiting:TokenExchange:TokenLimit", "1000");
        builder.UseSetting("Serilog:WriteTo:1:Args:path", Path.Combine(Path.GetTempPath(), "clippyjobs-tests", "idp-.log"));
    }
}
