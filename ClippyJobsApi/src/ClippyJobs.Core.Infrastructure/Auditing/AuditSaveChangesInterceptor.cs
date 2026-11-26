using System.Globalization;
using ClippyJobs.Core.Domain.Abstractions;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Hosting.Correlation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ClippyJobs.Core.Infrastructure.Auditing;

public sealed class AuditSaveChangesInterceptor(
    ICurrentActorAccessor actorAccessor,
    ICorrelationIdAccessor correlationIdAccessor,
    IClock clock) : SaveChangesInterceptor
{
    private const int MaxValueLength = 100;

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

    private static string DescribeChange(EntityEntry entry) => entry.State switch
    {
        EntityState.Added => $"{entry.Metadata.ClrType.Name} created",
        EntityState.Deleted => $"{entry.Metadata.ClrType.Name} deleted",
        _ => string.Join("; ", entry.Properties.Where(p => p.IsModified).Select(p =>
            $"{entry.Metadata.ClrType.Name}.{p.Metadata.Name}: {FormatValue(p.OriginalValue)} → {FormatValue(p.CurrentValue)}")),
    };

    private static string FormatValue(object? value) => value switch
    {
        null => "null",
        byte[] bytes => $"<{bytes.Length} bytes>",
        string text => Truncate(text, MaxValueLength),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => Truncate(value.ToString() ?? string.Empty, MaxValueLength),
    };

    private static string EntityIdOf(EntityEntry entry) =>
        string.Join(",", entry.Metadata.FindPrimaryKey()!.Properties.Select(p => entry.Property(p.Name).CurrentValue));

    private void AddAuditEntries(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        context.ChangeTracker.DetectChanges();

        var changedAggregates = context.ChangeTracker.Entries()
            .Where(e => e.Entity is IAggregateRoot && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();

        var actor = actorAccessor.Current;
        var correlationId = correlationIdAccessor.CorrelationId;
        var now = clock.UtcNow;

        foreach (var entry in changedAggregates)
        {
            var reason = (entry.Entity as IHasAuditReason)?.AuditReason;
            context.Set<AuditLogEntry>().Add(AuditLogEntry.Create(
                actor,
                Truncate(DescribeChange(entry), AuditLimits.Action),
                entry.Metadata.ClrType.Name,
                EntityIdOf(entry),
                reason is null ? null : Truncate(reason, AuditLimits.Reason),
                correlationId,
                now));
        }
    }
}
