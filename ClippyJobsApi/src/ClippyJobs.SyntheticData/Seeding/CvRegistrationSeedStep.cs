using ClippyJobs.Core.Application.Candidates;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.SyntheticData.Catalogue;
using Microsoft.Extensions.Logging;

namespace ClippyJobs.SyntheticData.Seeding;

public sealed class CvRegistrationSeedStep(CvRegistrationService registration, ICandidateRepository candidates, ILogger<CvRegistrationSeedStep> logger) : ISeedStep
{
    public string Name => "demo CVs";

    public int Order => 200;

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var registered = (await candidates.ListCvNamesAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);

        foreach (var demo in DemoCvCatalogue.All.Where(demo => !registered.Contains(demo.Name)))
        {
            var result = await registration.RegisterAsync(demo.Name, demo.Render(), cancellationToken);
            logger.LogInformation("Registered CV {CvName} with flags {Flags}", result.CvName, result.Flags);
        }
    }
}
