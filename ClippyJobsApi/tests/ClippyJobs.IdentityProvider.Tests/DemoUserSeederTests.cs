using System.Net;
using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Infrastructure;
using ClippyJobs.DbMigrator;
using ClippyJobs.DbMigrator.DemoUsers;
using ClippyJobs.TestSupport;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;

namespace ClippyJobs.IdentityProvider.Tests;

/// <summary>The demo users the migrator creates, each test on its own database.</summary>
[Collection(IdpHostDefinition.Name)]
public class DemoUserSeederTests(IdpFactory factory)
{
    private const string UserState = "SELECT CONCAT(COUNT(*), '/', CHECKSUM_AGG(CHECKSUM(Id, UserName, PasswordHash, SecurityStamp, ConcurrencyStamp))) FROM idp.AspNetUsers";

    [Fact]
    public async Task Every_demo_user_signs_in_with_the_login_as_password_and_gets_the_role()
    {
        var database = CreateDatabase();

        await SeedAsync(database);

        await AssertDemoUsersSignInAsync(database);
    }

    [Fact]
    public async Task A_second_run_changes_nothing()
    {
        var database = CreateDatabase();
        await SeedAsync(database);
        var before = Scalar(database, UserState);

        await SeedAsync(database);

        Assert.Equal(before, Scalar(database, UserState));
        Assert.Equal($"{DemoUser.All.Count}", Scalar(database, "SELECT COUNT(*) FROM idp.AspNetUserRoles"));
    }

    [Fact]
    public async Task A_missing_role_membership_is_added_again()
    {
        var database = CreateDatabase();
        await SeedAsync(database);
        Execute(database, "DELETE FROM idp.AspNetUserRoles");

        await SeedAsync(database);

        await AssertDemoUsersSignInAsync(database);
    }

    [Fact]
    public async Task A_refused_user_is_an_error()
    {
        var database = CreateDatabase();
        await using var provider = new ServiceCollection().AddLogging().AddDemoUsers(database)
            .Configure<IdentityOptions>(options => options.Password.RequireDigit = true)
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(scope.ServiceProvider.GetRequiredService<DemoUserSeeder>().SeedAsync);

        Assert.Contains("PasswordRequiresDigit", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Upgrading_a_database_with_the_former_tables_replaces_all_accounts()
    {
        var database = CreateDatabase();
        Execute(database, """
            DROP TABLE idp.AspNetUserTokens, idp.AspNetUserRoles, idp.AspNetUserLogins, idp.AspNetUserClaims, idp.AspNetRoleClaims, idp.AspNetUsers, idp.AspNetRoles;
            CREATE TABLE idp.Users (Id uniqueidentifier NOT NULL PRIMARY KEY, Login nvarchar(256) NOT NULL UNIQUE, PasswordHash nvarchar(512) NOT NULL);
            CREATE TABLE idp.UserRoles (UserId uniqueidentifier NOT NULL REFERENCES idp.Users (Id) ON DELETE CASCADE, Role nvarchar(100) NOT NULL, PRIMARY KEY (UserId, Role));
            INSERT INTO idp.Users VALUES ('11111111-1111-1111-1111-111111111111', N'recruiter', N'old'), ('22222222-2222-2222-2222-222222222222', N'anna', N'old');
            INSERT INTO idp.UserRoles SELECT Id, N'Recruiter' FROM idp.Users;
            DELETE FROM dbo.SchemaVersions WHERE ScriptName LIKE N'%0003_use_microsoft_identity_tables.sql';
            """);

        Migrate(database);
        await SeedAsync(database);

        await AssertDemoUsersSignInAsync(database);
        Assert.Equal("0", Scalar(database, "SELECT COUNT(*) FROM idp.AspNetUsers WHERE UserName = N'anna'"));
        Assert.Equal("0", Scalar(database, "SELECT COUNT(*) FROM sys.tables WHERE name IN ('Users', 'UserRoles') AND SCHEMA_NAME(schema_id) = 'idp'"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_registration_leaves_the_unit_of_work_of_core_alone(bool demoUsersFirst)
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();
        if (demoUsersFirst)
        {
            services.AddDemoUsers(null).AddClippyJobsInfrastructure(configuration);
        }
        else
        {
            services.AddClippyJobsInfrastructure(configuration);
            services.AddDemoUsers(null);
        }

        Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IUnitOfWork));
    }

    private async Task AssertDemoUsersSignInAsync(string database)
    {
        await using var host = factory.WithWebHostBuilder(builder => builder.UseSetting("ConnectionStrings:Idp", IdpFactory.IdpConnection(database)));
        using var client = host.CreateClient();
        foreach (var demoUser in DemoUser.All)
        {
            using var response = await TokenRequests.PasswordAsync(client, demoUser.Login, demoUser.Login);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await TokenRequests.ReadJsonAsync(response);
            var token = new JsonWebToken(body.GetProperty("access_token").GetString());
            Assert.Equal([demoUser.Role], token.Claims.Where(claim => claim.Type == "role").Select(claim => claim.Value));
        }
    }

    private string CreateDatabase()
    {
        var connection = new SqlConnectionStringBuilder(factory.Database.ConnectionString) { InitialCatalog = $"DemoUsers{Guid.NewGuid():N}" }.ConnectionString;
        Migrate(connection);
        return connection;
    }

    private static void Migrate(string connection)
    {
        var passwords = new DatabaseLoginPasswords { Api = SqlServerFixture.ApiDbPassword, Idp = SqlServerFixture.IdpDbPassword };
        var result = DatabaseMigrator.Migrate(connection, passwords, new LoggerUpgradeLog(Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance));
        Assert.True(result.Successful, result.Error?.Message);
    }

    private static async Task SeedAsync(string connection)
    {
        await using var provider = new ServiceCollection().AddLogging().AddDemoUsers(connection).BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DemoUserSeeder>().SeedAsync();
    }

    private static void Execute(string connectionString, string sql)
    {
        using var connection = new SqlConnection(connectionString);
        connection.Open();
        using var command = new SqlCommand(sql, connection);
        command.ExecuteNonQuery();
    }

    private static string? Scalar(string connectionString, string sql)
    {
        using var connection = new SqlConnection(connectionString);
        connection.Open();
        using var command = new SqlCommand(sql, connection);
        return Convert.ToString(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }
}
