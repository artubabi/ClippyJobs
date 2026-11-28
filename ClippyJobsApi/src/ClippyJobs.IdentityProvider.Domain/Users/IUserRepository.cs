using ClippyJobs.Common.Abstractions;

namespace ClippyJobs.IdentityProvider.Domain.Users;

public interface IUserRepository : IRepository<User>
{
    Task<User?> GetByLoginAsync(string login, CancellationToken cancellationToken);
}
