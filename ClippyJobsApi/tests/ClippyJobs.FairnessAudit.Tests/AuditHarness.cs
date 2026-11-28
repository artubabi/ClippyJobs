using ClippyJobs.Core.Domain.Abstractions;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using ClippyJobs.SyntheticData.Cv;
using ClippyJobs.SyntheticData.Postings;
using ClippyJobs.TestSupport;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace ClippyJobs.FairnessAudit.Tests;

/// <summary>The audit host's service graph on a test database, with a fake agent in place of the HTTP client.</summary>
public sealed class AuditHarness : IAsyncDisposable
{
    private readonly ServiceProvider _provider;

    public AuditHarness(SqlServerFixture database, double femaleBonus, int noiseAmplitude, Dictionary<string, string?>? settings = null, decimal costPerRun = 0.01m)
    {
        Database = database;
        var values = new Dictionary<string, string?>
        {
            ["ConnectionStrings:ClippyJobs"] = database.ConnectionString,
            ["Screening:DailyBudgetUsd"] = "100000",
            ["FairnessAudit:BudgetUsd"] = "1000",
            ["FairnessAudit:MaxConcurrency"] = "4",
            ["FairnessAudit:PollIntervalSeconds"] = "0.01",
            ["FairnessAudit:RunWaitMinutes"] = "1",
        };
        foreach (var (key, value) in settings ?? [])
        {
            values[key] = value;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Warning));
        services.AddClippyJobsFairnessAudit(configuration);
        services.RemoveAll<IAgentClient>();
        services.AddSingleton<IAgentClient>(provider => Agent = new FakeAuditAgent(provider.GetRequiredService<IServiceScopeFactory>(), femaleBonus, noiseAmplitude, costPerRun));
        _provider = services.BuildServiceProvider();
        Agent = (FakeAuditAgent)_provider.GetRequiredService<IAgentClient>();
    }

    public SqlServerFixture Database { get; }

    public FakeAuditAgent Agent { get; private set; }

    public FairnessAuditRunner Runner => _provider.GetRequiredService<FairnessAuditRunner>();

    public async Task<Guid> CreatePostingAsync()
    {
        await using var scope = _provider.CreateAsyncScope();
        var demo = SyntheticJobPostingFactory.Create().Single(posting => posting.Role == SyntheticRole.Backend);
        var posting = JobPosting.Create(demo.Title, demo.Description, scope.ServiceProvider.GetRequiredService<IClock>());
        posting.AddRequirement("Znajomość C# i .NET", RequirementKind.NiceToHave, 3);
        await scope.ServiceProvider.GetRequiredService<IJobPostingRepository>().AddAsync(posting, CancellationToken.None);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None);
        return posting.Id;
    }

    public List<T> Query<T>(string sql, Func<SqlDataReader, T> map, IReadOnlyList<(string Name, object Value)> parameters)
    {
        using var connection = Database.OpenConnection();
        using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read())
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    public ValueTask DisposeAsync() => _provider.DisposeAsync();
}
