using ClippyJobs.TestSupport;
using ClippyJobs.DbMigrator;
using Microsoft.Data.SqlClient;

namespace ClippyJobs.Api.IntegrationTests;

[Collection(ApiHostDefinition.Name)]
public class MigrationTests(ClippyJobsApiFactory factory)
{
    // Permission denied on an object, in the database, and on an object that is not visible (DROP)
    private static readonly int[] PermissionErrors = [229, 262, 3701];

    private SqlServerFixture Database => factory.Database;

    [Fact]
    public void Idp_schema_exists()
    {
        using var connection = Database.OpenConnection();
        using var command = new SqlCommand("SELECT COUNT(*) FROM sys.schemas WHERE name = 'idp'", connection);

        Assert.Equal(1, command.ExecuteScalar());
    }

    [Fact]
    public void Audit_log_table_exists()
    {
        using var connection = Database.OpenConnection();
        using var command = new SqlCommand("SELECT COUNT(*) FROM sys.tables WHERE name = 'AuditLogEntries' AND SCHEMA_NAME(schema_id) = 'dbo'", connection);

        Assert.Equal(1, command.ExecuteScalar());
    }

    [Fact]
    public void Running_the_migrator_again_executes_no_scripts()
    {
        var result = DatabaseMigrator.Migrate(Database.ConnectionString, new DatabaseLoginPasswords { Api = SqlServerFixture.ApiDbPassword, Idp = SqlServerFixture.IdpDbPassword }, new LoggerUpgradeLog(Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance));

        Assert.True(result.Successful);
        Assert.Empty(result.Scripts);
    }

    [Fact]
    public void Executed_scripts_are_recorded_in_SchemaVersions()
    {
        using var connection = Database.OpenConnection();
        using var command = new SqlCommand("SELECT COUNT(*) FROM dbo.SchemaVersions", connection);

        Assert.True((int)command.ExecuteScalar()! >= 2);
    }

    [Fact]
    public void Idp_login_cannot_read_core_tables()
    {
        var idpConnectionString = new SqlConnectionStringBuilder(Database.ConnectionString)
        {
            UserID = "clippyjobs_idp",
            Password = SqlServerFixture.IdpDbPassword,
        }.ConnectionString;
        using var connection = new SqlConnection(idpConnectionString);
        connection.Open();
        using var command = new SqlCommand("SELECT COUNT(*) FROM dbo.AuditLogEntries", connection);

        Assert.Throws<SqlException>(() => command.ExecuteScalar());
    }

    [Theory]
    [InlineData("SELECT COUNT(*) FROM dbo.AuditLogEntries")]
    [InlineData("INSERT INTO dbo.AuditLogEntries (Id, Actor, Action, EntityType, EntityId, OccurredAt) VALUES (NEWID(), N'System', N'Test', N'Test', N'Test', SYSDATETIMEOFFSET())")]
    [InlineData("INSERT INTO dbo.JobPostings SELECT * FROM dbo.JobPostings WHERE 1 = 0")]
    [InlineData("UPDATE dbo.JobPostings SET Title = Title WHERE 1 = 0")]
    [InlineData("DELETE FROM dbo.JobPostings WHERE 1 = 0")]
    public void Api_login_can_change_rows_and_append_to_the_audit_trail(string sql) => ExecuteAsApi(sql);

    [Theory]
    [InlineData("UPDATE dbo.AuditLogEntries SET Reason = NULL WHERE 1 = 0")]
    [InlineData("DELETE FROM dbo.AuditLogEntries WHERE 1 = 0")]
    [InlineData("SELECT COUNT(*) FROM dbo.SchemaVersions")]
    [InlineData("DELETE FROM dbo.SchemaVersions WHERE 1 = 0")]
    [InlineData("SELECT COUNT(*) FROM idp.OpenIddictApplications")]
    [InlineData("CREATE TABLE dbo.NotAllowed (Id INT)")]
    [InlineData("DROP TABLE dbo.JobRequirements")]
    public void Api_login_is_refused_everything_else(string sql)
    {
        var exception = Assert.Throws<SqlException>(() => ExecuteAsApi(sql));

        Assert.Contains(exception.Number, PermissionErrors);
    }

    private void ExecuteAsApi(string sql)
    {
        using var connection = new SqlConnection(Database.ApiConnectionString);
        connection.Open();
        using var command = new SqlCommand(sql, connection);
        command.ExecuteNonQuery();
    }
}
