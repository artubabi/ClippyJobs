namespace ClippyJobs.IdentityProvider.Application.Tokens;

public class IdpTokenOptions
{
    public string Audience { get; set; } = "clippyjobs-api";

    /// <summary>From the sign-in with the password: the lifetime of the session and of every token issued in it.</summary>
    public int UserTokenLifetimeMinutes { get; set; } = 60;

    public int ClientTokenLifetimeMinutes { get; set; } = 15;
}
