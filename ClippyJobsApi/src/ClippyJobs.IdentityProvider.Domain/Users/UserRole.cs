using ClippyJobs.Common.Abstractions;

namespace ClippyJobs.IdentityProvider.Domain.Users;

public class UserRole(Guid userId, string role) : IAggregateMember
{
    public Guid UserId { get; private set; } = userId;

    public string Role { get; private set; } = role;
}
