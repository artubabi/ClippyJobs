using System.Globalization;
using ClippyJobs.Core.Domain.Abstractions;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Hosting.Correlation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;

namespace ClippyJobs.Core.Infrastructure.Auditing;

public sealed class AuditSaveChangesInterceptor(
    ICurrentActorAccessor actorAccessor,
    ICorrelationIdAccessor correlationIdAccessor,
    IClock clock) : SaveChangesInterceptor
{
    private const int MaxValueLength = 100;

    private sealed record AggregateKey(Type Type, string Id);

    private sealed class AggregateChange(string? reason)
    {
        public string? Reason { get; set; } = reason;

        public List<string> Descriptions { get; } = [];
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        AddAuditEntries(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        AddAuditEntries(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private static string Truncate(string text, int maxLength) =>
        text.Length <= maxLength ? text : text[..(maxLength - 1)] + "…";

    private static string FormatValue(object? value) => value switch
    {
        null => "null",
        byte[] bytes => $"<{bytes.Length} bytes>",
        string text => Truncate(text, MaxValueLength),
        DateTimeOffset timestamp => timestamp.ToString("O", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => Truncate(value.ToString() ?? string.Empty, MaxValueLength),
    };

    private static string KeyOf(EntityEntry entry, IKey key) =>
        string.Join(",", key.Properties.Select(property => entry.Property(property.Name).CurrentValue));

    private static string DescribeRoot(EntityEntry entry) => entry.State switch
    {
        EntityState.Added => $"{entry.Metadata.ClrType.Name} created",
        EntityState.Deleted => $"{entry.Metadata.ClrType.Name} deleted",
        _ => DescribeModifiedProperties(entry, $"{entry.Metadata.ClrType.Name}."),
    };

    private static string DescribeMember(DbContext context, EntityEntry entry, IForeignKey rootKey)
    {
        var typeName = entry.Metadata.ClrType.Name;
        return entry.State switch
        {
            EntityState.Added => $"{typeName} added: {DescribeValues(context, entry, rootKey)}",
            EntityState.Deleted => $"{typeName} removed: {DescribeValues(context, entry, rootKey)}",
            _ => DescribeModifiedProperties(entry, $"{typeName}."),
        };
    }

    private static string DescribeModifiedProperties(EntityEntry entry, string prefix) =>
        string.Join("; ", entry.Properties
            .Where(property => property.IsModified && property.Metadata.FindAnnotation(AuditAnnotations.Ignore) is null)
            .Select(property => $"{prefix}{property.Metadata.Name}: {FormatValue(property.OriginalValue)} → {FormatValue(property.CurrentValue)}"));

    // Lists the values of a member, including foreign keys to other aggregates (which application was assessed) and the
    // changed parts of the member that are neither roots nor members themselves (the items of a proposal).
    private static string DescribeValues(DbContext context, EntityEntry entry, IForeignKey ownerKey)
    {
        var values = entry.Properties
            .Where(property => !property.Metadata.IsPrimaryKey() && !ownerKey.Properties.Contains(property.Metadata))
            .Select(property => $"{property.Metadata.Name}={FormatValue(property.CurrentValue)}")
            .ToList();

        foreach (var group in context.ChangeTracker.Entries()
                     .Where(candidate => candidate.State is EntityState.Added or EntityState.Deleted && candidate.Entity is not (IAggregateRoot or IAggregateMember))
                     .Select(candidate => (Entry: candidate, Key: OwnerKeyOf(candidate, entry)))
                     .Where(pair => pair.Key is not null)
                     .GroupBy(pair => pair.Entry.Metadata.ClrType.Name))
        {
            var parts = group.Select(pair => string.Join(" ", pair.Entry.Properties
                .Where(property => !property.Metadata.IsPrimaryKey() && !pair.Key!.Properties.Contains(property.Metadata))
                .Select(property => $"{property.Metadata.Name}={FormatValue(property.CurrentValue)}")));
            values.Add($"{group.Key}s=[{string.Join("; ", parts)}]");
        }

        return string.Join(", ", values);
    }

    private static IForeignKey? OwnerKeyOf(EntityEntry part, EntityEntry owner) =>
        part.Metadata.GetForeignKeys().FirstOrDefault(foreignKey =>
            foreignKey.DeleteBehavior == DeleteBehavior.Cascade
            && foreignKey.PrincipalEntityType == owner.Metadata
            && string.Join(",", foreignKey.Properties.Select(property => part.Property(property.Name).CurrentValue)) == KeyOf(owner, foreignKey.PrincipalKey));

    private static (AggregateKey Key, EntityEntry? Root, IForeignKey RootKey) FindRoot(DbContext context, EntityEntry member)
    {
        var rootKeys = member.Metadata.GetForeignKeys()
            .Where(foreignKey => foreignKey.DeleteBehavior == DeleteBehavior.Cascade && typeof(IAggregateRoot).IsAssignableFrom(foreignKey.PrincipalEntityType.ClrType))
            .ToList();

        if (rootKeys.Count != 1)
        {
            throw new InvalidOperationException(
                $"{member.Metadata.ClrType.Name} is an {nameof(IAggregateMember)} and needs exactly one cascading foreign key to an {nameof(IAggregateRoot)} to be audited, but has {rootKeys.Count}.");
        }

        var foreignKey = rootKeys[0];
        var rootId = string.Join(",", foreignKey.Properties.Select(property => member.Property(property.Name).CurrentValue));
        var root = context.ChangeTracker.Entries().FirstOrDefault(candidate =>
            candidate.Metadata == foreignKey.PrincipalEntityType && KeyOf(candidate, foreignKey.PrincipalKey) == rootId);
        return (new AggregateKey(foreignKey.PrincipalEntityType.ClrType, rootId), root, foreignKey);
    }

    private void AddAuditEntries(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        context.ChangeTracker.DetectChanges();

        var changed = context.ChangeTracker.Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();

        var changes = new Dictionary<AggregateKey, AggregateChange>();

        foreach (var entry in changed.Where(entry => entry.Entity is IAggregateRoot))
        {
            var key = new AggregateKey(entry.Metadata.ClrType, KeyOf(entry, entry.Metadata.FindPrimaryKey()!));
            Record(changes, key, entry, entry, DescribeRoot(entry));
        }

        foreach (var entry in changed.Where(entry => entry.Entity is IAggregateMember))
        {
            var (key, root, rootKey) = FindRoot(context, entry);
            Record(changes, key, entry, root, DescribeMember(context, entry, rootKey));
        }

        var actor = actorAccessor.Current;
        var correlationId = correlationIdAccessor.CorrelationId;
        var now = clock.UtcNow;

        foreach (var (key, change) in changes.Where(pair => pair.Value.Descriptions.Count > 0))
        {
            context.Set<AuditLogEntry>().Add(AuditLogEntry.Create(
                actor,
                Truncate(string.Join("; ", change.Descriptions), AuditLimits.Action),
                key.Type.Name,
                key.Id,
                change.Reason is null ? null : Truncate(change.Reason, AuditLimits.Reason),
                correlationId,
                now));
        }
    }

    // The reason of a changed member itself (such as a decided proposal) wins over the one of its root, whatever the recording order.
    private static void Record(Dictionary<AggregateKey, AggregateChange> changes, AggregateKey key, EntityEntry changed, EntityEntry? root, string description)
    {
        var ownReason = ReferenceEquals(changed, root) ? null : (changed.Entity as IHasAuditReason)?.AuditReason;
        var reason = ownReason ?? (root?.Entity as IHasAuditReason)?.AuditReason;
        if (!changes.TryGetValue(key, out var change))
        {
            change = new AggregateChange(reason);
            changes[key] = change;
        }

        change.Reason = ownReason ?? change.Reason ?? reason;
        if (description.Length > 0)
        {
            change.Descriptions.Add(description);
        }
    }
}
