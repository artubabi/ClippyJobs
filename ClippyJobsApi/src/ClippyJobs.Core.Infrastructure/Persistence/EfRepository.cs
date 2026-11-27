using ClippyJobs.Core.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.Core.Infrastructure.Persistence;

public class EfRepository<T>(ClippyJobsDbContext context) : IRepository<T>
    where T : class, IAggregateRoot
{
    protected ClippyJobsDbContext Context => context;

    protected DbSet<T> Set => context.Set<T>();

    public virtual Task<T?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Set.FindAsync([id], cancellationToken).AsTask();

    public virtual async Task AddAsync(T aggregate, CancellationToken cancellationToken) =>
        await Set.AddAsync(aggregate, cancellationToken);

    public virtual void Remove(T aggregate) => Set.Remove(aggregate);
}
