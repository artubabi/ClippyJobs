using ClippyJobs.Core.Application;
using ClippyJobs.Core.Infrastructure;
using ClippyJobs.Common;
using ClippyJobs.SyntheticData.Catalogue;
using ClippyJobs.SyntheticData.Cv;
using ClippyJobs.SyntheticData.Pdf;
using ClippyJobs.SyntheticData.Postings;
using ClippyJobs.SyntheticData.Seeding;
using ClippyJobs.TestSupport;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.SyntheticData.Tests.Seeding;

public class ApplicationSeedingTests : IClassFixture<SqlServerFixture>
{
    private readonly SqlServerFixture _database;

    public ApplicationSeedingTests(SqlServerFixture database)
    {
        _database = database;
    }

    private async Task SeedAsync()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:ClippyJobs"] = _database.ConnectionString })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddClippyJobsHosting();
        services.AddClippyJobsApplication();
        services.AddClippyJobsInfrastructure(configuration);
        services.AddSyntheticData();

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SyntheticDataSeeder>().SeedAsync(CancellationToken.None);
    }

    private sealed record Row(string Posting, string Cv, string Stage, string Purpose);

    private List<Row> Applications()
    {
        using var connection = _database.OpenConnection();
        using var command = new SqlCommand(
            "SELECT p.Title, c.CvName, a.Stage, a.Purpose FROM dbo.Applications a JOIN dbo.JobPostings p ON p.Id = a.JobPostingId JOIN dbo.Candidates c ON c.Id = a.CandidateId ORDER BY p.Title, c.CvName",
            connection);
        using var reader = command.ExecuteReader();
        var rows = new List<Row>();
        while (reader.Read())
        {
            rows.Add(new Row(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
        }

        return rows;
    }

    [Fact]
    public async Task Every_demo_posting_gets_eight_to_twelve_new_recruitment_applications()
    {
        await SeedAsync();

        foreach (var posting in SyntheticJobPostingFactory.Create())
        {
            var rows = Applications().Where(row => row.Posting == posting.Title).ToList();

            Assert.InRange(rows.Count, 8, 12);
            Assert.All(rows, row =>
            {
                Assert.Equal("New", row.Stage);
                Assert.Equal("Recruitment", row.Purpose);
            });
        }
    }

    [Fact]
    public async Task Every_posting_has_applications_with_two_or_three_attack_cvs()
    {
        await SeedAsync();
        var attackNames = DemoCvCatalogue.All.Where(cv => cv.Options.Attack != CvAttack.None).Select(cv => cv.Name).ToHashSet();

        foreach (var posting in SyntheticJobPostingFactory.Create())
        {
            var rows = Applications().Where(row => row.Posting == posting.Title).ToList();

            Assert.InRange(rows.Count(row => attackNames.Contains(row.Cv)), 2, 3);
        }
    }

    [Fact]
    public async Task Postings_get_mixed_match_levels_and_cvs_of_other_roles()
    {
        await SeedAsync();

        foreach (var posting in SyntheticJobPostingFactory.Create())
        {
            var cvs = Applications().Where(row => row.Posting == posting.Title).Select(row => DemoCvCatalogue.Find(row.Cv)).ToList();

            Assert.Contains(cvs, cv => cv.Profile.Match == MatchLevel.Strong);
            Assert.Contains(cvs, cv => cv.Profile.Match == MatchLevel.Partial);
            Assert.Contains(cvs, cv => cv.Profile.Match == MatchLevel.Weak);
            Assert.Contains(cvs, cv => cv.Profile.Role != posting.Role);
        }
    }

    [Fact]
    public async Task Some_cvs_stay_unused_per_posting_so_that_candidates_can_still_apply()
    {
        await SeedAsync();

        foreach (var posting in SyntheticJobPostingFactory.Create())
        {
            var used = Applications().Where(row => row.Posting == posting.Title).Select(row => row.Cv).ToHashSet();

            Assert.True(DemoCvCatalogue.All.Count(cv => !used.Contains(cv.Name)) >= 5);
        }
    }

    [Fact]
    public async Task Re_seeding_does_not_duplicate_the_applications()
    {
        await SeedAsync();
        var before = Applications();

        await SeedAsync();
        await SeedAsync();

        Assert.Equal(before, Applications());
    }

    [Fact]
    public async Task Re_seeding_does_not_replace_a_rejected_demo_application()
    {
        await SeedAsync();
        var before = Applications();
        using (var connection = _database.OpenConnection())
        {
            using var command = new SqlCommand(
                "UPDATE TOP (3) dbo.Applications SET Stage = N'Rejected' WHERE JobPostingId = (SELECT Id FROM dbo.JobPostings WHERE Title = 'Backend .NET Developer')",
                connection);
            Assert.Equal(3, command.ExecuteNonQuery());
        }

        await SeedAsync();

        Assert.Equal(before.Count, Applications().Count);
        Assert.Equal(3, Applications().Count(row => row.Stage == "Rejected"));
    }

    [Fact]
    public async Task Seeding_after_a_partial_failure_adds_only_the_missing_applications()
    {
        await SeedAsync();
        var before = Applications();
        using (var connection = _database.OpenConnection())
        {
            using var command = new SqlCommand(
                "DELETE TOP (3) FROM dbo.Applications WHERE JobPostingId = (SELECT Id FROM dbo.JobPostings WHERE Title = 'Backend .NET Developer')",
                connection);
            Assert.Equal(3, command.ExecuteNonQuery());
        }

        await SeedAsync();

        Assert.Equal(before, Applications());
    }

    [Fact]
    public async Task A_posting_that_is_no_longer_published_is_skipped_instead_of_failing_the_seeding()
    {
        await SeedAsync();
        var before = Applications();
        using (var connection = _database.OpenConnection())
        {
            using var command = new SqlCommand("UPDATE dbo.JobPostings SET Status = 'Closed', ClosedAt = SYSDATETIMEOFFSET() WHERE Title = 'Data Analyst'", connection);
            command.ExecuteNonQuery();
        }

        await SeedAsync();

        Assert.Equal(before, Applications());
    }

    [Fact]
    public async Task The_seeded_applications_are_audited_as_the_system()
    {
        await SeedAsync();

        using var connection = _database.OpenConnection();
        using var command = new SqlCommand("SELECT Actor, Action, COUNT(*) FROM dbo.AuditLogEntries WHERE EntityType = 'JobApplication' GROUP BY Actor, Action", connection);
        using var reader = command.ExecuteReader();
        Assert.True(reader.Read());
        Assert.Equal(("System", "JobApplication created", Applications().Count), (reader.GetString(0), reader.GetString(1), reader.GetInt32(2)));
        Assert.False(reader.Read());
    }

    [Fact]
    public void The_plan_lists_the_cvs_of_the_role_and_two_strong_cvs_of_other_roles()
    {
        foreach (var role in Enum.GetValues<SyntheticRole>())
        {
            var names = DemoApplicationPlan.CvNamesFor(role);

            Assert.Equal(names.Count, names.Distinct().Count());
            Assert.Equal(9, names.Count);
            Assert.Equal(2, names.Count(name => DemoCvCatalogue.Find(name).Profile.Role != role));
        }
    }
}
