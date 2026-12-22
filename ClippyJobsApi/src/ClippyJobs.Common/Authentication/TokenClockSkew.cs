namespace ClippyJobs.Common.Authentication;

public static class TokenClockSkew
{
    /// <summary>
    /// How long a host accepts a token after its expiry (arc42 8.3), for small clock differences between the hosts. The default of the JWT bearer
    /// handler is 5 minutes, which is longer than the shortest token lives, and the identity provider allows none.
    /// </summary>
    public static readonly TimeSpan Allowed = TimeSpan.FromSeconds(5);
}
