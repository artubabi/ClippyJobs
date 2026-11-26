using ClippyJobs.SyntheticData.Postings;
using ClippyJobs.SyntheticData.Seeding;
using ClippyJobs.TestSupport;
using ClippyJobs.Core.Infrastructure;
using ClippyJobs.Core.Application;
using ClippyJobs.Hosting;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.SyntheticData.Tests.Seeding;

public class JobPostingSeedingTests : IClassFixture<SqlServerFixture>
{
    private readonly SqlServerFixture _database;

    public JobPostingSeedingTests(SqlServerFixture database)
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

    private List<(string Title, string Status, int Requirements)> Postings()
    {
        using var connection = _database.OpenConnection();
        using var command = new SqlCommand(
            "SELECT p.Title, p.Status, (SELECT COUNT(*) FROM dbo.JobRequirements r WHERE r.JobPostingId = p.Id) FROM dbo.JobPostings p ORDER BY p.Title",
            connection);
        using var reader = command.ExecuteReader();
        var postings = new List<(string, string, int)>();
        while (reader.Read())
        {
            postings.Add((reader.GetString(0), reader.GetString(1), reader.GetInt32(2)));
        }

        return postings;
    }

    [Fact]
    public async Task Seeds_published_postings_with_their_requirements()
    {
        await SeedAsync();

        var expected = SyntheticJobPostingFactory.Create();
        var seeded = Postings().Where(posting => expected.Any(e => e.Title == posting.Title)).ToList();
        Assert.Equal(expected.Count, seeded.Count);
        Assert.All(seeded, posting =>
        {
            Assert.Equal("Published", posting.Status);
            Assert.Equal(expected.Single(e => e.Title == posting.Title).Requirements.Count, posting.Requirements);
        });
    }

    [Fact]
    public async Task Running_the_seeder_again_does_not_duplicate_the_postings()
    {
        await SeedAsync();
        var before = Postings();

        await SeedAsync();
        await SeedAsync();

        Assert.Equal(before, Postings());
    }

    [Fact]
    public async Task Does_not_touch_a_posting_that_already_exists_in_another_state()
    {
        await SeedAsync();
        using (var connection = _database.OpenConnection())
        {
            using var command = new SqlCommand("UPDATE dbo.JobPostings SET Status = 'Closed', ClosedAt = SYSDATETIMEOFFSET() WHERE Title = 'Data Analyst'", connection);
            command.ExecuteNonQuery();
        }

        await SeedAsync();

        Assert.Contains(Postings(), posting => posting.Title == "Data Analyst" && posting.Status == "Closed");
        Assert.Equal(1, Postings().Count(posting => posting.Title == "Data Analyst"));
    }

    [Fact]
    public async Task Seeding_is_audited_with_the_system_as_actor()
    {
        await SeedAsync();

        using var connection = _database.OpenConnection();
        using var command = new SqlCommand(
            "SELECT DISTINCT a.Actor FROM dbo.AuditLogEntries a JOIN dbo.JobPostings p ON a.EntityId = CONVERT(nvarchar(100), p.Id) WHERE a.EntityType = 'JobPosting' AND p.Title = 'Backend .NET Developer'",
            connection);
        using var reader = command.ExecuteReader();
        var actors = new List<string>();
        while (reader.Read())
        {
            actors.Add(reader.GetString(0));
        }

        Assert.Equal(["System"], actors);
    }
}
