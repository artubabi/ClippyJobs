namespace ClippyJobs.IdentityProvider.Application.Tools;

public class SigningKeyService(ISigningKeyGenerator generator)
{
    // One line, so the value fits a single .env variable; the IdP turns the escapes back into line breaks when it loads the key
    public string GenerateConfigurationValue() => generator.GeneratePem().ReplaceLineEndings("\\n");
}
