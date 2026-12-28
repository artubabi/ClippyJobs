using System.Security.Claims;
using ClippyJobs.IdentityProvider.Application.Tokens;
using ClippyJobs.IdentityProvider.Domain.Users;
using Microsoft.Extensions.Options;

namespace ClippyJobs.IdentityProvider.Application.Sessions;

public class UserSessionService(
    IUserDirectory users,
    TokenGrantFactory grantFactory,
    ITokenPrincipalFactory principalFactory,
    IOptions<IdpTokenOptions> options,
    TimeProvider timeProvider)
{
    // Token lifetimes are whole seconds
    private static readonly TimeSpan ShortestLifetime = TimeSpan.FromSeconds(1);

    /// <summary>The session of the user with this login and password, or null.</summary>
    public async Task<UserSession?> SignInAsync(string login, string password, CancellationToken cancellationToken)
    {
        var user = await users.AuthenticateAsync(login, password, cancellationToken);
        return user is null
            ? null
            : new UserSession(user.Id.ToString(), user.Roles, timeProvider.GetUtcNow().AddMinutes(options.Value.UserTokenLifetimeMinutes));
    }

    /// <summary>
    /// The principal an authorization code is issued for, or null when the session has ended. The token lives for the rest of the session:
    /// a full lifetime would let a tab that signs in at the end of a session outlive it.
    /// </summary>
    public ClaimsPrincipal? Authorize(UserSession session) =>
        RestOf(session.ExpiresAt) is { } rest ? principalFactory.Create(grantFactory.ForUser(session.Subject, session.Roles, rest)) : null;

    /// <summary>The time until the end of a session, or null when it has ended.</summary>
    public TimeSpan? RestOf(DateTimeOffset expiresAt)
    {
        var rest = expiresAt - timeProvider.GetUtcNow();
        return rest < ShortestLifetime ? null : rest;
    }
}
