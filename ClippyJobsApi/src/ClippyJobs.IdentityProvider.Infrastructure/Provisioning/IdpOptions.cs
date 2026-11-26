namespace ClippyJobs.IdentityProvider.Infrastructure.Provisioning;

public class IdpOptions
{
    public string Issuer { get; set; } = string.Empty;

    public string SigningKeyPem { get; set; } = string.Empty;

    public List<IdpUserOptions> Users { get; set; } = [];

    public List<IdpClientOptions> Clients { get; set; } = [];
}

public class IdpUserOptions
{
    public string Login { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    public List<string> Roles { get; set; } = [];
}

public class IdpClientOptions
{
    public string ClientId { get; set; } = string.Empty;

    public string ClientSecret { get; set; } = string.Empty;

    public List<string> Roles { get; set; } = [];
}
