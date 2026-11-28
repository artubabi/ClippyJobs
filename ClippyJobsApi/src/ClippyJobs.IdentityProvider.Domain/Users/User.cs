using ClippyJobs.Common.Abstractions;

namespace ClippyJobs.IdentityProvider.Domain.Users;

public class User : Entity<Guid>, IAggregateRoot
{
    private readonly List<UserRole> _roles = [];

    private User()
        : base(Guid.Empty)
    {
        Login = string.Empty;
        PasswordHash = string.Empty;
    }

    public User(string login, string passwordHash, IEnumerable<string> roles)
        : base(Guid.NewGuid())
    {
        Login = login;
        PasswordHash = passwordHash;
        ReplaceRoles(roles);
    }

    public string Login { get; private set; }

    public string PasswordHash { get; private set; }

    public IReadOnlyCollection<UserRole> Roles => _roles;

    public IReadOnlyCollection<string> RoleNames => [.. _roles.Select(r => r.Role)];

    public bool VerifyPassword(string password, IPasswordHasher passwordHasher) => passwordHasher.Verify(PasswordHash, password);

    public void ChangePasswordHash(string passwordHash) => PasswordHash = passwordHash;

    public void ReplaceRoles(IEnumerable<string> roles)
    {
        var wanted = roles.Distinct(StringComparer.Ordinal).ToList();
        _roles.RemoveAll(existing => !wanted.Contains(existing.Role));
        foreach (var role in wanted.Where(role => _roles.All(existing => existing.Role != role)))
        {
            _roles.Add(new UserRole(Id, role));
        }
    }
}
