using ClippyJobs.Common;
using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Application;
using ClippyJobs.Core.Application.Fairness;
using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using ClippyJobs.SyntheticData.Cv;
using ClippyJobs.Core.Infrastructure;
using ClippyJobs.SyntheticData.Postings;
using ClippyJobs.TestSupport;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace ClippyJobs.SyntheticData.Tests.Fairness;

/// <summary>The service graph the API runs audits with, on a test database, with a fake agent in place of the HTTP client.</summary>
public sealed class AuditHarness : IAsyncDisposable
{
    private readonly ServiceProvider _provider;

    public AuditHarness(SqlServerFixture database, double femaleBonus, int noiseAmplitude, Dictionary<string, string?>? settings = null, decimal costPerRun = 0.01m)
    {
        Database = database;
        var values = new Dictionary<string, string?>
        {
            ["ConnectionStrings:ClippyJobs"] = database.ApiConnectionString,
            ["Screening:DailyBudgetUsd"] = "1",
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
        services.AddClippyJobsHosting();
        services.AddClippyJobsApplication();
        services.AddClippyJobsInfrastructure(configuration);
        services.AddAuditPairSource();
        services.Configure<ScreeningOptions>(configuration.GetSection("Screening"));
        services.Configure<FairnessAuditOptions>(configuration.GetSection("FairnessAudit"));
        services.RemoveAll<IAgentClient>();
        services.AddSingleton<IAgentClient>(provider => Agent = new FakeAuditAgent(provider.GetRequiredService<IServiceScopeFactory>(), femaleBonus, noiseAmplitude, costPerRun));
        _provider = services.BuildServiceProvider();
        Agent = (FakeAuditAgent)_provider.GetRequiredService<IAgentClient>();
    }

    public SqlServerFixture Database { get; }

    public FakeAuditAgent Agent { get; private set; }

    public FairnessAuditRunner Runner => _provider.GetRequiredService<FairnessAuditRunner>();

    /// <summary>Creates the audit in <c>Running</c>, as the start endpoint does after its checks, and runs it like the background service.</summary>
    public async Task<AuditOutcome> RunAsync(Guid postingId, FairnessAuditRequest request, CancellationToken cancellationToken)
    {
        Guid auditId;
        await using (var scope = _provider.CreateAsyncScope())
        {
            var run = FairnessAuditRun.Create(postingId, request.DistinctAttributes, request.Pairs, request.Repetitions, request.ControlPairs, request.EffectiveSeed, request.BudgetUsd, scope.ServiceProvider.GetRequiredService<IClock>());
            await scope.ServiceProvider.GetRequiredService<IFairnessAuditRepository>().AddAsync(run, CancellationToken.None);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None);
            auditId = run.Id;
        }

        return await Runner.RunAsync(auditId, cancellationToken);
    }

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
