using System.Security.Cryptography;
using ClippyJobs.IdentityProvider.Api;
using ClippyJobs.IdentityProvider.Infrastructure.Users;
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

    public static string UserPassword { get; } = $"pw-{Guid.NewGuid():N}";

    public static string ClientSecret { get; } = $"secret-{Guid.NewGuid():N}";

    public SqlServerFixture Database { get; } = new();

    public string SigningKeyPem { get; } = RSA.Create(2048).ExportPkcs8PrivateKeyPem();

    public string UserPasswordHash { get; } = new PasswordHasher<IdpUser>().HashPassword(new IdpUser("x", string.Empty, []), UserPassword);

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
        builder.UseSetting("Idp:Clients:0:ClientId", ClientId);
        builder.UseSetting("Idp:Clients:0:ClientSecret", ClientSecret);
        builder.UseSetting("Idp:Clients:0:Roles:0", "Writer");
        builder.UseSetting("RateLimiting:Token:TokenLimit", "1000");
        builder.UseSetting("Serilog:WriteTo:1:Args:path", Path.Combine(Path.GetTempPath(), "clippyjobs-tests", "idp-.log"));
    }
}
