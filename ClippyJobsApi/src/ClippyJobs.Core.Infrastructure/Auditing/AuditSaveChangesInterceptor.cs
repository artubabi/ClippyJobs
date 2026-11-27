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

    private static string DescribeMember(EntityEntry entry)
    {
        var typeName = entry.Metadata.ClrType.Name;
        return entry.State switch
        {
            EntityState.Added => $"{typeName} added: {DescribeValues(entry)}",
            EntityState.Deleted => $"{typeName} removed: {DescribeValues(entry)}",
            _ => DescribeModifiedProperties(entry, $"{typeName}."),
        };
    }

    private static string DescribeModifiedProperties(EntityEntry entry, string prefix) =>
        string.Join("; ", entry.Properties.Where(property => property.IsModified).Select(property =>
            $"{prefix}{property.Metadata.Name}: {FormatValue(property.OriginalValue)} → {FormatValue(property.CurrentValue)}"));

    private static string DescribeValues(EntityEntry entry) =>
        string.Join(", ", entry.Properties
            .Where(property => !property.Metadata.IsPrimaryKey() && !property.Metadata.IsForeignKey())
            .Select(property => $"{property.Metadata.Name}={FormatValue(property.CurrentValue)}"));

    private static (AggregateKey Key, EntityEntry? Root)? FindRoot(DbContext context, EntityEntry member)
    {
        foreach (var foreignKey in member.Metadata.GetForeignKeys())
        {
            if (foreignKey.DeleteBehavior != DeleteBehavior.Cascade || !typeof(IAggregateRoot).IsAssignableFrom(foreignKey.PrincipalEntityType.ClrType))
            {
                continue;
            }

            var rootId = string.Join(",", foreignKey.Properties.Select(property => member.Property(property.Name).CurrentValue));
            var root = context.ChangeTracker.Entries().FirstOrDefault(candidate =>
                candidate.Metadata == foreignKey.PrincipalEntityType && KeyOf(candidate, foreignKey.PrincipalKey) == rootId);
            return (new AggregateKey(foreignKey.PrincipalEntityType.ClrType, rootId), root);
        }

        return null;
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
            Record(changes, key, entry, DescribeRoot(entry));
        }

        foreach (var entry in changed.Where(entry => entry.Entity is IAggregateMember))
        {
            if (FindRoot(context, entry) is var (key, root))
            {
                Record(changes, key, root, DescribeMember(entry));
            }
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

    private static void Record(Dictionary<AggregateKey, AggregateChange> changes, AggregateKey key, EntityEntry? root, string description)
    {
        var reason = (root?.Entity as IHasAuditReason)?.AuditReason;
        if (!changes.TryGetValue(key, out var change))
        {
            change = new AggregateChange(reason);
            changes[key] = change;
        }

        change.Reason ??= reason;
        if (description.Length > 0)
        {
            change.Descriptions.Add(description);
        }
    }
}
