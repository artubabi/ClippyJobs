namespace ClippyJobs.IdentityProvider.Infrastructure.Users;

public class IdpUser
{
    private readonly List<IdpUserRole> _roles = [];

    private IdpUser()
    {
        Login = string.Empty;
        PasswordHash = string.Empty;
    }

    public IdpUser(string login, string passwordHash, IEnumerable<string> roles)
    {
        Id = Guid.NewGuid();
        Login = login;
        PasswordHash = passwordHash;
        ReplaceRoles(roles);
    }

    public Guid Id { get; private set; }

    public string Login { get; private set; }

    public string PasswordHash { get; private set; }

    public IReadOnlyCollection<IdpUserRole> Roles => _roles;

    public IReadOnlyCollection<string> RoleNames => [.. _roles.Select(r => r.Role)];

    public void ChangePasswordHash(string passwordHash) => PasswordHash = passwordHash;

    public void ReplaceRoles(IEnumerable<string> roles)
    {
        var wanted = roles.Distinct(StringComparer.Ordinal).ToList();
        _roles.RemoveAll(existing => !wanted.Contains(existing.Role));
        foreach (var role in wanted.Where(role => _roles.All(existing => existing.Role != role)))
        {
            _roles.Add(new IdpUserRole(Id, role));
        }
    }
}
