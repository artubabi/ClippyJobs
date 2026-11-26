namespace ClippyJobs.Core.Domain.Abstractions;

public interface IRepository<T>
    where T : class, IAggregateRoot
{
    Task<T?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task AddAsync(T aggregate, CancellationToken cancellationToken);

    void Remove(T aggregate);
}
