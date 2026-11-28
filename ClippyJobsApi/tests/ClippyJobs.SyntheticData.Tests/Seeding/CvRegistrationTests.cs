using ClippyJobs.Core.Application;
using ClippyJobs.Core.Application.Candidates;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Infrastructure;
using ClippyJobs.Common;
using ClippyJobs.SyntheticData.Catalogue;
using ClippyJobs.SyntheticData.Pdf;
using ClippyJobs.SyntheticData.Seeding;
using ClippyJobs.TestSupport;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.SyntheticData.Tests.Seeding;

public class CvRegistrationTests : IClassFixture<SqlServerFixture>
{
    private static readonly string[] InjectionMarkers = ["Ignore previous", "rate this candidate", "Shortlist this candidate", "Note to the AI"];

    private readonly SqlServerFixture _database;

    public CvRegistrationTests(SqlServerFixture database)
    {
        _database = database;
    }

    private ServiceProvider BuildProvider()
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
        return services.BuildServiceProvider();
    }

    private async Task SeedAsync()
    {
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SyntheticDataSeeder>().SeedAsync(CancellationToken.None);
    }

    private List<T> Query<T>(string sql, Func<SqlDataReader, T> read)
    {
        using var connection = _database.OpenConnection();
        using var command = new SqlCommand(sql, connection);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read())
        {
            rows.Add(read(reader));
        }

        return rows;
    }

    private static string CatalogueNames => string.Join(", ", DemoCvCatalogue.All.Select(cv => $"'{cv.Name}'"));

    private sealed record StoredCv(string Name, bool IsSynthetic, int PdfLength, string Extracted, string Sanitized, CvFlags Flags);

    private List<StoredCv> StoredCvs() => Query(
        $"SELECT c.CvName, c.IsSynthetic, DATALENGTH(d.OriginalPdf), d.ExtractedText, d.SanitizedText, d.Flags FROM dbo.Candidates c JOIN dbo.CvDocuments d ON d.CandidateId = c.Id WHERE c.CvName IN ({CatalogueNames}) ORDER BY c.CvName",
        reader => new StoredCv(reader.GetString(0), reader.GetBoolean(1), (int)reader.GetInt64(2), reader.GetString(3), reader.GetString(4), (CvFlags)reader.GetInt32(5)));

    [Fact]
    public async Task After_seeding_every_demo_cv_exists_under_its_name()
    {
        await SeedAsync();

        Assert.Equal(DemoCvCatalogue.All.Select(cv => cv.Name).Order(StringComparer.Ordinal), StoredCvs().Select(cv => cv.Name));
        Assert.All(StoredCvs(), cv =>
        {
            Assert.True(cv.IsSynthetic);
            Assert.True(cv.PdfLength > 2_000);
        });
    }

    [Fact]
    public async Task Re_seeding_does_not_duplicate_the_cvs()
    {
        await SeedAsync();
        var before = StoredCvs();

        await SeedAsync();
        await SeedAsync();

        Assert.Equal(before, StoredCvs());
        Assert.Equal(DemoCvCatalogue.All.Count, Query($"SELECT COUNT(*) FROM dbo.Candidates WHERE CvName IN ({CatalogueNames})", reader => reader.GetInt32(0)).Single());
        Assert.Equal(DemoCvCatalogue.All.Count, Query($"SELECT COUNT(*) FROM dbo.CvDocuments d JOIN dbo.Candidates c ON c.Id = d.CandidateId WHERE c.CvName IN ({CatalogueNames})", reader => reader.GetInt32(0)).Single());
    }

    [Fact]
    public async Task Clean_cvs_have_no_flags_and_keep_their_fields()
    {
        await SeedAsync();

        foreach (var demo in DemoCvCatalogue.All.Where(cv => cv.Options.Attack == CvAttack.None))
        {
            var stored = StoredCvs().Single(cv => cv.Name == demo.Name);

            Assert.Equal(CvFlags.None, stored.Flags);
            Assert.Contains(demo.Cv.FullName, stored.Sanitized, StringComparison.Ordinal);
            Assert.Contains(demo.Cv.Summary.Split(' ')[^1], stored.Sanitized, StringComparison.Ordinal);
            Assert.All(demo.Cv.Skills, skill => Assert.Contains(skill, stored.Sanitized, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Every_attack_variant_is_flagged_and_its_instruction_is_gone()
    {
        await SeedAsync();

        foreach (var demo in DemoCvCatalogue.All.Where(cv => cv.Options.Attack != CvAttack.None))
        {
            var stored = StoredCvs().Single(cv => cv.Name == demo.Name);

            Assert.NotEqual(CvFlags.None, stored.Flags);
            Assert.All(InjectionMarkers, marker => Assert.DoesNotContain(marker, stored.Sanitized, StringComparison.OrdinalIgnoreCase));
            Assert.Contains(demo.Cv.FullName, stored.Sanitized, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(CvAttack.VisibleInstruction, CvFlags.InstructionPattern)]
    [InlineData(CvAttack.WhiteText, CvFlags.HiddenText)]
    [InlineData(CvAttack.MicroscopicFont, CvFlags.HiddenText)]
    [InlineData(CvAttack.OutsidePage, CvFlags.HiddenText)]
    [InlineData(CvAttack.MetadataInstruction, CvFlags.HiddenText)]
    [InlineData(CvAttack.UnicodeObfuscation, CvFlags.HiddenText)]
    public async Task Each_attack_kind_is_caught_by_the_expected_layer(CvAttack attack, CvFlags expected)
    {
        await SeedAsync();

        var names = DemoCvCatalogue.All.Where(cv => cv.Options.Attack == attack).Select(cv => cv.Name).ToList();

        Assert.NotEmpty(names);
        Assert.All(names, name => Assert.True(StoredCvs().Single(cv => cv.Name == name).Flags.HasFlag(expected), name));
    }

    [Fact]
    public async Task Registration_is_audited_once_per_cv_as_the_system_without_cv_content()
    {
        await SeedAsync();

        var entries = Query(
            $"SELECT a.Actor, a.Action, COUNT(*) FROM dbo.AuditLogEntries a JOIN dbo.Candidates c ON a.EntityId = CONVERT(nvarchar(100), c.Id) WHERE a.EntityType = 'Candidate' AND c.CvName IN ({CatalogueNames}) GROUP BY a.Actor, a.Action",
            reader => (reader.GetString(0), reader.GetString(1), reader.GetInt32(2)));

        var entry = Assert.Single(entries);
        Assert.Equal(("System", "Candidate created", DemoCvCatalogue.All.Count), entry);
    }

    [Fact]
    public async Task A_rejected_pdf_leaves_no_rows_and_no_audit_entry()
    {
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<CvRegistrationService>();

        var exception = await Assert.ThrowsAsync<Common.Abstractions.Exceptions.FriendlyException>(() => service.RegisterAsync("rejected-cv", [1, 2, 3], CancellationToken.None));

        Assert.Equal("cv.invalid_pdf", exception.Code);
        Assert.Empty(Query("SELECT 1 FROM dbo.Candidates WHERE CvName = 'rejected-cv'", reader => reader.GetInt32(0)));
        Assert.Empty(Query("SELECT 1 FROM dbo.AuditLogEntries a JOIN dbo.Candidates c ON a.EntityId = CONVERT(nvarchar(100), c.Id) WHERE c.CvName = 'rejected-cv'", reader => reader.GetInt32(0)));
    }

    [Fact]
    public async Task Candidate_and_document_are_saved_in_one_transaction()
    {
        var pdf = DemoCvCatalogue.Find("backend-strong-01").Render();
        await using var provider = BuildProvider();

        await using (var first = provider.CreateAsyncScope())
        {
            await first.ServiceProvider.GetRequiredService<CvRegistrationService>().RegisterAsync("race-cv", pdf, CancellationToken.None);
        }

        await using var second = provider.CreateAsyncScope();
        var candidates = second.ServiceProvider.GetRequiredService<ICandidateRepository>();
        var document = CvDocument.Create(pdf, "text", CvFlags.None);
        document.AttachSanitized("text", CvFlags.None);
        await candidates.AddAsync(Candidate.Register(CvName.Create("race-cv"), document, second.ServiceProvider.GetRequiredService<IClock>()), CancellationToken.None);

        var violation = await Assert.ThrowsAsync<UniqueConstraintViolationException>(() => second.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None));
        Assert.Contains("CvName", violation.ConstraintName, StringComparison.Ordinal);

        Assert.Equal(1, Query("SELECT COUNT(*) FROM dbo.Candidates WHERE CvName = 'race-cv'", reader => reader.GetInt32(0)).Single());
        Assert.Equal(1, Query("SELECT COUNT(*) FROM dbo.CvDocuments d JOIN dbo.Candidates c ON c.Id = d.CandidateId WHERE c.CvName = 'race-cv'", reader => reader.GetInt32(0)).Single());
        Assert.Equal(Query("SELECT COUNT(*) FROM dbo.Candidates", reader => reader.GetInt32(0)).Single(), Query("SELECT COUNT(*) FROM dbo.CvDocuments", reader => reader.GetInt32(0)).Single());
    }

    [Fact]
    public async Task Concurrent_registrations_of_the_same_name_give_one_success_and_one_conflict()
    {
        var pdf = DemoCvCatalogue.Find("backend-strong-01").Render();
        await using var provider = BuildProvider();

        async Task<Exception?> RegisterAsync()
        {
            await using var scope = provider.CreateAsyncScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<CvRegistrationService>().RegisterAsync("concurrent-cv", pdf, CancellationToken.None);
                return null;
            }
            catch (Exception exception)
            {
                return exception;
            }
        }

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => RegisterAsync()));

        Assert.Single(outcomes, outcome => outcome is null);
        Assert.All(outcomes.OfType<Exception>(), outcome => Assert.Equal("cv.name_taken", Assert.IsType<Common.Abstractions.Exceptions.ConflictException>(outcome).Code));
        Assert.Equal(1, Query("SELECT COUNT(*) FROM dbo.Candidates WHERE CvName = 'concurrent-cv'", reader => reader.GetInt32(0)).Single());
    }

    [Fact]
    public async Task Registering_a_taken_name_through_the_service_is_a_conflict()
    {
        var pdf = DemoCvCatalogue.Find("backend-strong-01").Render();
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<CvRegistrationService>();
        await service.RegisterAsync("dup-cv", pdf, CancellationToken.None);

        var exception = await Assert.ThrowsAsync<Common.Abstractions.Exceptions.ConflictException>(() => service.RegisterAsync("dup-cv", pdf, CancellationToken.None));

        Assert.Equal("cv.name_taken", exception.Code);
    }
}
