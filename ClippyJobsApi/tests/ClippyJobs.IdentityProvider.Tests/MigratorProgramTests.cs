using System.Diagnostics;
using ClippyJobs.DbMigrator.DemoUsers;
using ClippyJobs.TestSupport;
using Microsoft.Data.SqlClient;

namespace ClippyJobs.IdentityProvider.Tests;

/// <summary>Runs the migrator as its own process, as the container does: exit code, log and the order of its steps.</summary>
[Collection(IdpHostDefinition.Name)]
public class MigratorProgramTests(IdpFactory factory)
{
    [Fact]
    public async Task Demo_users_and_synthetic_data_are_both_saved_in_one_run()
    {
        var database = NewDatabase();

        var (exitCode, output) = await RunAsync(database, seedSyntheticData: true);

        Assert.True(exitCode == 0, output);
        Assert.Equal(DemoUser.All.Count, Count(database, "SELECT COUNT(*) FROM idp.AspNetUserRoles"));
        Assert.True(Count(database, "SELECT COUNT(*) FROM dbo.JobPostings") > 0);
    }

    [Fact]
    public async Task Without_synthetic_data_only_the_demo_users_are_created()
    {
        var database = NewDatabase();

        var (exitCode, output) = await RunAsync(database, seedSyntheticData: false);

        Assert.True(exitCode == 0, output);
        Assert.Equal(DemoUser.All.Count, Count(database, "SELECT COUNT(*) FROM idp.AspNetUserRoles"));
        Assert.Equal(0, Count(database, "SELECT COUNT(*) FROM dbo.JobPostings"));
    }

    [Fact]
    public async Task A_failure_to_create_the_demo_users_ends_with_exit_code_1_and_logs_no_password()
    {
        var database = NewDatabase();
        await RunAsync(database, seedSyntheticData: false);
        Count(database, "DELETE FROM idp.AspNetUsers; DROP TABLE idp.AspNetUserRoles; SELECT 0");

        var (exitCode, output) = await RunAsync(database, seedSyntheticData: false);

        Assert.Equal(1, exitCode);
        Assert.Contains("Creating the demo users failed", output, StringComparison.Ordinal);
        Assert.All(DemoUser.All, user => Assert.DoesNotContain(user.Login, output, StringComparison.Ordinal));
        Assert.DoesNotContain(SqlServerFixture.ApiDbPassword, output, StringComparison.Ordinal);
        Assert.DoesNotContain(SqlServerFixture.IdpDbPassword, output, StringComparison.Ordinal);
    }

    private string NewDatabase() =>
        new SqlConnectionStringBuilder(factory.Database.ConnectionString) { InitialCatalog = $"Migrator{Guid.NewGuid():N}" }.ConnectionString;

    private static async Task<(int ExitCode, string Output)> RunAsync(string database, bool seedSyntheticData)
    {
        var workingDirectory = Directory.CreateTempSubdirectory("migrator");
        try
        {
            var start = new ProcessStartInfo("dotnet", [typeof(DemoUser).Assembly.Location])
            {
                WorkingDirectory = workingDirectory.FullName,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            start.Environment["ConnectionStrings__ClippyJobs"] = database;
            start.Environment["API_DB_PASSWORD"] = SqlServerFixture.ApiDbPassword;
            start.Environment["IDP_DB_PASSWORD"] = SqlServerFixture.IdpDbPassword;
            start.Environment["Serilog__WriteTo__0__Name"] = "Console"; // appsettings.json is not in the working directory
            start.Environment["SEED_SYNTHETIC_DATA"] = seedSyntheticData.ToString();

            using var process = Process.Start(start)!;
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            return (process.ExitCode, await output + await error);
        }
        finally
        {
            workingDirectory.Delete(recursive: true);
        }
    }

    private static int Count(string database, string sql)
    {
        using var connection = new SqlConnection(database);
        connection.Open();
        using var command = new SqlCommand(sql, connection);
        return (int)command.ExecuteScalar()!;
    }
}
