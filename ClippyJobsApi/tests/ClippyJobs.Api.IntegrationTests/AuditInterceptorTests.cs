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
            IF OBJECT_ID('dbo.TestChildren') IS NULL
                CREATE TABLE dbo.TestChildren
                (
                    Id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
                    TestAggregateId UNIQUEIDENTIFIER NOT NULL,
                    Label NVARCHAR(200) NOT NULL
                );
            IF OBJECT_ID('dbo.TestLinks') IS NULL
                CREATE TABLE dbo.TestLinks
                (
                    Id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
                    TestAggregateId UNIQUEIDENTIFIER NOT NULL,
                    OtherAggregateId UNIQUEIDENTIFIER NOT NULL,
                    Note NVARCHAR(200) NOT NULL
                );
            IF OBJECT_ID('dbo.TestLinkParts') IS NULL
                CREATE TABLE dbo.TestLinkParts
                (
                    Id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
                    TestLinkId UNIQUEIDENTIFIER NOT NULL,
                    Position INT NOT NULL,
                    Target UNIQUEIDENTIFIER NOT NULL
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

    [Fact]
    public async Task Adding_a_child_is_audited_under_its_unchanged_aggregate()
    {
        var aggregate = await SaveNewAggregateAsync("Parent");
        _actor.Current = Actor.Recruiter;

        await using (var context = CreateContext())
        {
            var loaded = await context.TestAggregates.Include(a => a.Children).SingleAsync(a => a.Id == aggregate.Id);
            loaded.AddChild("first child");
            await context.SaveChangesAsync(CancellationToken.None);
        }

        var entries = await LoadEntriesAsync(aggregate.Id);
        var entry = Assert.Single(entries, e => e.Actor == Actor.Recruiter);
        Assert.Equal(nameof(TestAggregate), entry.EntityType);
        Assert.Equal("TestChild added: Label=first child", entry.Action);
    }

    [Fact]
    public async Task Removing_a_child_is_audited_under_its_aggregate()
    {
        var aggregate = await SaveNewAggregateAsync("Parent");
        await using (var context = CreateContext())
        {
            var loaded = await context.TestAggregates.Include(a => a.Children).SingleAsync(a => a.Id == aggregate.Id);
            loaded.AddChild("to remove");
            await context.SaveChangesAsync(CancellationToken.None);
        }

        _actor.Current = Actor.Agent;
        await using (var context = CreateContext())
        {
            var loaded = await context.TestAggregates.Include(a => a.Children).SingleAsync(a => a.Id == aggregate.Id);
            loaded.RemoveChild(loaded.Children.Single().Id);
            await context.SaveChangesAsync(CancellationToken.None);
        }

        var entry = Assert.Single(await LoadEntriesAsync(aggregate.Id), e => e.Actor == Actor.Agent);
        Assert.Equal("TestChild removed: Label=to remove", entry.Action);
    }

    [Fact]
    public async Task Modifying_a_child_is_audited_with_the_changed_property()
    {
        _actor.Current = Actor.Candidate;
        var aggregate = await SaveNewAggregateAsync("Parent");
        await using (var context = CreateContext())
        {
            var loaded = await context.TestAggregates.Include(a => a.Children).SingleAsync(a => a.Id == aggregate.Id);
            loaded.AddChild("old label");
            await context.SaveChangesAsync(CancellationToken.None);
        }

        _actor.Current = Actor.System;
        await using (var context = CreateContext())
        {
            var loaded = await context.TestAggregates.Include(a => a.Children).SingleAsync(a => a.Id == aggregate.Id);
            loaded.Children.Single().Relabel("new label");
            await context.SaveChangesAsync(CancellationToken.None);
        }

        var entry = Assert.Single(await LoadEntriesAsync(aggregate.Id), e => e.Actor == Actor.System);
        Assert.Equal("TestChild.Label: old label → new label", entry.Action);
    }

    [Fact]
    public async Task Changes_to_an_aggregate_and_its_children_in_one_save_produce_one_entry()
    {
        var aggregate = await SaveNewAggregateAsync("Parent");
        _actor.Current = Actor.Recruiter;

        await using (var context = CreateContext())
        {
            var loaded = await context.TestAggregates.Include(a => a.Children).SingleAsync(a => a.Id == aggregate.Id);
            loaded.Rename("Renamed", "because");
            loaded.AddChild("child");
            await context.SaveChangesAsync(CancellationToken.None);
        }

        var entry = Assert.Single(await LoadEntriesAsync(aggregate.Id), e => e.Actor == Actor.Recruiter);
        Assert.Contains("TestAggregate.Name: Parent → Renamed", entry.Action, StringComparison.Ordinal);
        Assert.Contains("TestChild added: Label=child", entry.Action, StringComparison.Ordinal);
        Assert.Equal("because", entry.Reason);
    }

    [Fact]
    public async Task The_reason_of_a_changed_member_is_used_when_its_root_has_none()
    {
        var aggregate = await SaveNewAggregateAsync("Parent");
        await AddChildAsync(aggregate.Id, "old");
        _actor.Current = Actor.Recruiter;

        await using (var context = CreateContext())
        {
            var loaded = await context.TestAggregates.Include(a => a.Children).SingleAsync(a => a.Id == aggregate.Id);
            loaded.Children.Single().Relabel("new", "member reason");
            await context.SaveChangesAsync(CancellationToken.None);
        }

        var entry = Assert.Single(await LoadEntriesAsync(aggregate.Id), e => e.Actor == Actor.Recruiter);
        Assert.Equal("member reason", entry.Reason);
    }

    [Fact]
    public async Task The_reason_of_a_changed_member_wins_over_the_one_of_its_root_in_the_same_save()
    {
        var aggregate = await SaveNewAggregateAsync("Parent");
        await AddChildAsync(aggregate.Id, "old");
        _actor.Current = Actor.Recruiter;

        await using (var context = CreateContext())
        {
            var loaded = await context.TestAggregates.Include(a => a.Children).SingleAsync(a => a.Id == aggregate.Id);
            loaded.Rename("Renamed", "root reason");
            loaded.Children.Single().Relabel("new", "member reason");
            await context.SaveChangesAsync(CancellationToken.None);
        }

        var entry = Assert.Single(await LoadEntriesAsync(aggregate.Id), e => e.Actor == Actor.Recruiter);
        Assert.Equal("member reason", entry.Reason);
    }

    [Fact]
    public async Task A_member_without_a_reason_falls_back_to_the_reason_of_its_root()
    {
        var aggregate = await SaveNewAggregateAsync("Parent");
        await AddChildAsync(aggregate.Id, "old");
        _actor.Current = Actor.Recruiter;

        await using (var context = CreateContext())
        {
            var loaded = await context.TestAggregates.Include(a => a.Children).SingleAsync(a => a.Id == aggregate.Id);
            loaded.Rename("Renamed", "root reason");
            loaded.Children.Single().Relabel("new");
            await context.SaveChangesAsync(CancellationToken.None);
        }

        var entry = Assert.Single(await LoadEntriesAsync(aggregate.Id), e => e.Actor == Actor.Recruiter);
        Assert.Equal("root reason", entry.Reason);
    }

    [Fact]
    public async Task A_member_is_audited_with_its_foreign_keys_to_other_aggregates_and_its_parts()
    {
        var aggregate = await SaveNewAggregateAsync("Owner");
        var other = await SaveNewAggregateAsync("Other");
        var target = Guid.NewGuid();
        _actor.Current = Actor.Agent;

        await using (var context = CreateContext())
        {
            var link = new TestLink(aggregate.Id, other.Id, "assessed");
            context.Add(link);
            context.Add(new TestLinkPart(link.Id, 1, target));
            await context.SaveChangesAsync(CancellationToken.None);
        }

        var entry = Assert.Single(await LoadEntriesAsync(aggregate.Id), e => e.Actor == Actor.Agent);
        Assert.Equal(nameof(TestAggregate), entry.EntityType);
        Assert.Equal($"TestLink added: Note=assessed, OtherAggregateId={other.Id}, TestLinkParts=[Position=1 Target={target}]", entry.Action);
        Assert.DoesNotContain(await LoadEntriesAsync(other.Id), e => e.Actor == Actor.Agent);
    }

    [Fact]
    public async Task A_member_with_two_cascading_foreign_keys_to_roots_fails_loudly()
    {
        await using var context = CreateContext();
        context.Add(new TestAmbiguousMember(Guid.NewGuid(), Guid.NewGuid()));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => context.SaveChangesAsync(CancellationToken.None));

        Assert.Contains("TestAmbiguousMember", exception.Message, StringComparison.Ordinal);
        Assert.Contains("exactly one cascading foreign key", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_member_without_a_cascading_foreign_key_to_a_root_fails_loudly()
    {
        await using var context = CreateContext();
        context.Add(new TestOrphanMember(Guid.NewGuid()));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => context.SaveChangesAsync(CancellationToken.None));

        Assert.Contains("TestOrphanMember", exception.Message, StringComparison.Ordinal);
    }

    private async Task AddChildAsync(Guid aggregateId, string label)
    {
        await using var context = CreateContext();
        var loaded = await context.TestAggregates.Include(a => a.Children).SingleAsync(a => a.Id == aggregateId);
        loaded.AddChild(label);
        await context.SaveChangesAsync(CancellationToken.None);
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

    private sealed class TestLink : Entity<Guid>, IAggregateMember
    {
        private TestLink()
            : base(Guid.Empty)
        {
            Note = string.Empty;
        }

        public TestLink(Guid testAggregateId, Guid otherAggregateId, string note)
            : base(Guid.NewGuid())
        {
            TestAggregateId = testAggregateId;
            OtherAggregateId = otherAggregateId;
            Note = note;
        }

        public Guid TestAggregateId { get; private set; }

        public Guid OtherAggregateId { get; private set; }

        public string Note { get; private set; }
    }

    private sealed class TestLinkPart : Entity<Guid>
    {
        private TestLinkPart()
            : base(Guid.Empty)
        {
        }

        public TestLinkPart(Guid testLinkId, int position, Guid target)
            : base(Guid.NewGuid())
        {
            TestLinkId = testLinkId;
            Position = position;
            Target = target;
        }

        public Guid TestLinkId { get; private set; }

        public int Position { get; private set; }

        public Guid Target { get; private set; }
    }

    private sealed class TestAmbiguousMember(Guid firstId, Guid secondId) : Entity<Guid>(Guid.NewGuid()), IAggregateMember
    {
        public Guid FirstId { get; private set; } = firstId;

        public Guid SecondId { get; private set; } = secondId;
    }

    private sealed class TestOrphanMember(Guid ownerId) : Entity<Guid>(Guid.NewGuid()), IAggregateMember
    {
        public Guid OwnerId { get; private set; } = ownerId;
    }

    private sealed class TestChild : Entity<Guid>, IAggregateMember, IHasAuditReason
    {
        private string? _reason;

        private TestChild()
            : base(Guid.Empty)
        {
            Label = string.Empty;
        }

        public TestChild(Guid testAggregateId, string label)
            : base(Guid.NewGuid())
        {
            TestAggregateId = testAggregateId;
            Label = label;
        }

        public Guid TestAggregateId { get; private set; }

        public string Label { get; private set; }

        string? IHasAuditReason.AuditReason => _reason;

        public void Relabel(string label, string? reason = null)
        {
            Label = label;
            _reason = reason;
        }
    }

    private sealed class TestAggregate : Entity<Guid>, IAggregateRoot, IHasAuditReason
    {
        private readonly List<TestChild> _children = [];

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

        public IReadOnlyCollection<TestChild> Children => _children;

        public void AddChild(string label) => _children.Add(new TestChild(Id, label));

        public void RemoveChild(Guid id) => _children.RemoveAll(child => child.Id == id);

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
                builder.HasMany(a => a.Children).WithOne().HasForeignKey(c => c.TestAggregateId);
                builder.Navigation(a => a.Children).UsePropertyAccessMode(PropertyAccessMode.Field);
            });
            modelBuilder.Entity<TestLink>(builder =>
            {
                builder.ToTable("TestLinks");
                builder.Property(l => l.Id).ValueGeneratedNever();
                builder.HasOne<TestAggregate>().WithMany().HasForeignKey(l => l.TestAggregateId).OnDelete(DeleteBehavior.Cascade);
                builder.HasOne<TestAggregate>().WithMany().HasForeignKey(l => l.OtherAggregateId).OnDelete(DeleteBehavior.NoAction);
            });
            modelBuilder.Entity<TestLinkPart>(builder =>
            {
                builder.ToTable("TestLinkParts");
                builder.Property(p => p.Id).ValueGeneratedNever();
                builder.HasOne<TestLink>().WithMany().HasForeignKey(p => p.TestLinkId).OnDelete(DeleteBehavior.Cascade);
            });
            modelBuilder.Entity<TestAmbiguousMember>(builder =>
            {
                builder.ToTable("TestAmbiguousMembers");
                builder.Property(m => m.Id).ValueGeneratedNever();
                builder.HasOne<TestAggregate>().WithMany().HasForeignKey(m => m.FirstId).OnDelete(DeleteBehavior.Cascade);
                builder.HasOne<TestAggregate>().WithMany().HasForeignKey(m => m.SecondId).OnDelete(DeleteBehavior.Cascade);
            });
            modelBuilder.Entity<TestOrphanMember>(builder =>
            {
                builder.ToTable("TestOrphanMembers");
                builder.Property(m => m.Id).ValueGeneratedNever();
                builder.HasOne<TestAggregate>().WithMany().HasForeignKey(m => m.OwnerId).OnDelete(DeleteBehavior.NoAction);
            });
            modelBuilder.Entity<TestChild>(builder =>
            {
                builder.ToTable("TestChildren");
                builder.Property(c => c.Id).ValueGeneratedNever();
            });
        }
    }
}
