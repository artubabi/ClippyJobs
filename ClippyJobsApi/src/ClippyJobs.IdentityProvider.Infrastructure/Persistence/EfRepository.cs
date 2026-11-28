using ClippyJobs.Common.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.IdentityProvider.Infrastructure.Persistence;

public class EfRepository<T>(IdpDbContext context) : IRepository<T>
    where T : class, IAggregateRoot
{
    protected DbSet<T> Set => context.Set<T>();

    public virtual Task<T?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Set.FindAsync([id], cancellationToken).AsTask();

    public virtual async Task AddAsync(T aggregate, CancellationToken cancellationToken) =>
        await Set.AddAsync(aggregate, cancellationToken);

    public virtual void Remove(T aggregate) => Set.Remove(aggregate);
}
