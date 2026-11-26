namespace ClippyJobs.IdentityProvider.Infrastructure.Tokens;

public class IdpTokenOptions
{
    public string Audience { get; set; } = "clippyjobs-api";

    public int UserTokenLifetimeMinutes { get; set; } = 60;

    public int ClientTokenLifetimeMinutes { get; set; } = 15;
}
