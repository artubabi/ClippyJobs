using ClippyJobs.Core.Domain.Abstractions;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Core.Infrastructure.Auditing;
using ClippyJobs.Core.Infrastructure.Persistence.Configurations;
using ClippyJobs.Hosting.Correlation;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.Api.IntegrationTests;

[Collection(ApiHostDefinition.Name)]
public class AuditInterceptorTests : IAsyncLifetime
{
    private readonly ClippyJobsApiFactory _factory;
    private readonly FakeActorAccessor _actor = new();
    private readonly FakeCorrelationIdAccessor _correlation = new() { CorrelationId = "corr-123" };
    private readonly FakeClock _clock = new();

    public AuditInterceptorTests(ClippyJobsApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync()
    {
        using var connection = _factory.Database.OpenConnection();
        using var command = new SqlCommand(
            """
            IF OBJECT_ID('dbo.TestAggregates') IS NULL
                CREATE TABLE dbo.TestAggregates
                (
                    Id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
                    Code NVARCHAR(50) NOT NULL UNIQUE,
                    Name NVARCHAR(200) NOT NULL,
                    AuditReason NVARCHAR(200) NULL
                );
            """,
            connection);
        command.ExecuteNonQuery();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Theory]
    [InlineData(Actor.Candidate)]
    [InlineData(Actor.Recruiter)]
    [InlineData(Actor.Agent)]
    [InlineData(Actor.System)]
    public async Task Added_aggregate_is_audited_with_the_current_actor(Actor actor)
    {
        _actor.Current = actor;
        var aggregate = new TestAggregate("code-" + Guid.NewGuid(), "Initial");

        await using (var context = CreateContext())
        {
            context.TestAggregates.Add(aggregate);
            await context.SaveChangesAsync(CancellationToken.None);
        }

        var entry = Assert.Single(await LoadEntriesAsync(aggregate.Id));
        Assert.Equal(actor, entry.Actor);
        Assert.Equal("TestAggregate created", entry.Action);
        Assert.Equal(nameof(TestAggregate), entry.EntityType);
        Assert.Equal("corr-123", entry.CorrelationId);
        Assert.Equal(_clock.UtcNow, entry.OccurredAt);
    }

    [Fact]
    public async Task Modified_aggregate_is_audited_with_changed_properties_and_reason()
    {
        var aggregate = await SaveNewAggregateAsync("Before");
        _actor.Current = Actor.Recruiter;

        await using (var context = CreateContext())
        {
            var loaded = await context.TestAggregates.SingleAsync(a => a.Id == aggregate.Id);
            loaded.Rename("After", "name was wrong");
            await context.SaveChangesAsync(CancellationToken.None);
        }

        var entries = await LoadEntriesAsync(aggregate.Id);
        var update = Assert.Single(entries, e => e.Actor == Actor.Recruiter);
        Assert.Contains("TestAggregate.Name: Before → After", update.Action, StringComparison.Ordinal);
        Assert.Equal("name was wrong", update.Reason);
    }

    [Fact]
    public async Task Deleted_aggregate_is_audited()
    {
        var aggregate = await SaveNewAggregateAsync("To delete");
        _actor.Current = Actor.Agent;

        await using (var context = CreateContext())
        {
            var loaded = await context.TestAggregates.SingleAsync(a => a.Id == aggregate.Id);
            context.TestAggregates.Remove(loaded);
            await context.SaveChangesAsync(CancellationToken.None);
        }

        var entries = await LoadEntriesAsync(aggregate.Id);
        Assert.Contains(entries, e => e.Actor == Actor.Agent && e.Action == "TestAggregate deleted");
    }

    [Fact]
    public async Task Unchanged_aggregate_writes_no_entry()
    {
        var aggregate = await SaveNewAggregateAsync("Same");

        await using (var context = CreateContext())
        {
            await context.TestAggregates.SingleAsync(a => a.Id == aggregate.Id);
            await context.SaveChangesAsync(CancellationToken.None);
        }

        Assert.Single(await LoadEntriesAsync(aggregate.Id));
    }

    [Fact]
    public async Task Audit_entries_are_not_audited_themselves()
    {
        var aggregate = await SaveNewAggregateAsync("Audited");

        await using var context = CreateContext();
        var entityTypes = await context.Set<AuditLogEntry>().Select(e => e.EntityType).Distinct().ToListAsync(CancellationToken.None);

        Assert.DoesNotContain(nameof(AuditLogEntry), entityTypes);
        Assert.NotEqual(Guid.Empty, aggregate.Id);
    }

    [Fact]
    public async Task Failed_save_writes_neither_the_change_nor_the_audit_entry()
    {
        var code = "dup-" + Guid.NewGuid();
        await SaveNewAggregateAsync("First", code);
        var duplicate = new TestAggregate(code, "Second");

        await using (var context = CreateContext())
        {
            context.TestAggregates.Add(duplicate);
            await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(CancellationToken.None));
        }

        Assert.Empty(await LoadEntriesAsync(duplicate.Id));
    }

    private async Task<TestAggregate> SaveNewAggregateAsync(string name, string? code = null)
    {
        var aggregate = new TestAggregate(code ?? "code-" + Guid.NewGuid(), name);
        await using var context = CreateContext();
        context.TestAggregates.Add(aggregate);
        await context.SaveChangesAsync(CancellationToken.None);
        return aggregate;
    }

    private async Task<List<AuditLogEntry>> LoadEntriesAsync(Guid entityId)
    {
        await using var context = CreateContext();
        var id = entityId.ToString();
        return await context.Set<AuditLogEntry>().Where(e => e.EntityId == id).ToListAsync(CancellationToken.None);
    }

    private TestDbContext CreateContext()
    {
        var interceptor = new AuditSaveChangesInterceptor(_actor, _correlation, _clock);
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseSqlServer(_factory.Database.ConnectionString)
            .AddInterceptors(interceptor)
            .Options;
        return new TestDbContext(options);
    }

    private sealed class FakeActorAccessor : ICurrentActorAccessor
    {
        public Actor Current { get; set; } = Actor.System;
    }

    private sealed class FakeCorrelationIdAccessor : ICorrelationIdAccessor
    {
        public string? CorrelationId { get; set; }
    }

    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class TestAggregate : Entity<Guid>, IAggregateRoot, IHasAuditReason
    {
        private TestAggregate()
            : base(Guid.Empty)
        {
            Code = string.Empty;
            Name = string.Empty;
        }

        public TestAggregate(string code, string name)
            : base(Guid.NewGuid())
        {
            Code = code;
            Name = name;
        }

        public string Code { get; private set; }

        public string Name { get; private set; }

        public string? AuditReason { get; private set; }

        public void Rename(string name, string reason)
        {
            Name = name;
            AuditReason = reason;
        }
    }

    private sealed class TestDbContext(DbContextOptions<TestDbContext> options) : DbContext(options)
    {
        public DbSet<TestAggregate> TestAggregates => Set<TestAggregate>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.ApplyConfiguration(new AuditLogEntryConfiguration());
            modelBuilder.Entity<TestAggregate>(builder =>
            {
                builder.ToTable("TestAggregates");
                builder.Property(a => a.Id).ValueGeneratedNever();
            });
        }
    }
}
