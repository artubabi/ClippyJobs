using ClippyJobs.DbMigrator;
using DbUp.Engine.Output;
using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace ClippyJobs.TestSupport;

public sealed class SqlServerFixture : IAsyncLifetime
{
    public const string IdpDbPassword = "Test-Idp-Passw0rd!";
    public const string ApiDbPassword = "Test-Api-Passw0rd!";

    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04").Build();

    public string ConnectionString { get; private set; } = string.Empty;

    /// <summary>The login the API uses in production. Run the application under test with it, so that a missing permission fails a test.</summary>
    public string ApiConnectionString => new SqlConnectionStringBuilder(ConnectionString)
    {
        UserID = "clippyjobs_api",
        Password = ApiDbPassword,
    }.ConnectionString;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        ConnectionString = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = "ClippyJobsTests",
        }.ConnectionString;

        var result = DatabaseMigrator.Migrate(ConnectionString, new DatabaseLoginPasswords { Api = ApiDbPassword, Idp = IdpDbPassword }, new NoopUpgradeLog());
        if (!result.Successful)
        {
            throw new InvalidOperationException("Test database migration failed", result.Error);
        }
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();

    public SqlConnection OpenConnection()
    {
        var connection = new SqlConnection(ConnectionString);
        connection.Open();
        return connection;
    }

    private sealed class NoopUpgradeLog : IUpgradeLog
    {
        public void LogTrace(string format, object[] args)
        {
        }

        public void LogDebug(string format, object[] args)
        {
        }

        public void LogInformation(string format, object[] args)
        {
        }

        public void LogWarning(string format, object[] args)
        {
        }

        public void LogError(string format, object[] args)
        {
        }

        public void LogError(Exception ex, string format, object[] args)
        {
        }
    }
}
