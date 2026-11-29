namespace ClippyJobs.IdentityProvider.Application.Tools;

public interface ISigningKeyGenerator
{
    string GeneratePem();
}
