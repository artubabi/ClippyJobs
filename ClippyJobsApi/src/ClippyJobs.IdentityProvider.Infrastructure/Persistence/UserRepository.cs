using ClippyJobs.IdentityProvider.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.IdentityProvider.Infrastructure.Persistence;

public class UserRepository(IdpDbContext context) : EfRepository<User>(context), IUserRepository
{
    public override Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Set.Include(user => user.Roles).SingleOrDefaultAsync(user => user.Id == id, cancellationToken);

    public Task<User?> GetByLoginAsync(string login, CancellationToken cancellationToken) =>
        Set.Include(user => user.Roles).SingleOrDefaultAsync(user => user.Login == login, cancellationToken);
}
