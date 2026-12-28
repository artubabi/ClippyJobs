using DbUp;
using DbUp.Engine;
using DbUp.Engine.Output;

namespace ClippyJobs.DbMigrator;

public static class DatabaseMigrator
{
    private const string CoreScriptsPrefix = "ClippyJobs.DbMigrator.Scripts.Core.";
    private const string IdpScriptsPrefix = "ClippyJobs.DbMigrator.Scripts.Idp.";

    public static DatabaseUpgradeResult Migrate(string connectionString, DatabaseLoginPasswords passwords, IUpgradeLog log)
    {
        EnsureDatabase.For.SqlDatabase(connectionString, log);

        var upgrader = DeployChanges.To
            .SqlDatabase(connectionString)
            .WithScriptsEmbeddedInAssembly(
                typeof(DatabaseMigrator).Assembly,
                name => name.StartsWith(CoreScriptsPrefix, StringComparison.Ordinal) || name.StartsWith(IdpScriptsPrefix, StringComparison.Ordinal))
            .WithVariable("ApiDbPassword", passwords.Api)
            .WithVariable("IdpDbPassword", passwords.Idp)
            .JournalToSqlTable("dbo", "SchemaVersions")
            .LogTo(log)
            .Build();

        return upgrader.PerformUpgrade();
    }
}
