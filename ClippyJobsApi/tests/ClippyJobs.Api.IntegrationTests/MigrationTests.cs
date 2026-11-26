using ClippyJobs.TestSupport;
using ClippyJobs.DbMigrator;
using Microsoft.Data.SqlClient;

namespace ClippyJobs.Api.IntegrationTests;

[Collection(ApiHostDefinition.Name)]
public class MigrationTests(ClippyJobsApiFactory factory)
{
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
        var result = DatabaseMigrator.Migrate(Database.ConnectionString, SqlServerFixture.IdpDbPassword, new LoggerUpgradeLog(Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance));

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
}
