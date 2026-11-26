using Microsoft.Extensions.Logging;

namespace ClippyJobs.SyntheticData.Seeding;

public sealed class SyntheticDataSeeder(IEnumerable<ISeedStep> steps, ILogger<SyntheticDataSeeder> logger)
{
    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        foreach (var step in steps.OrderBy(step => step.Order))
        {
            logger.LogInformation("Seeding {Step}", step.Name);
            await step.SeedAsync(cancellationToken);
        }
    }
}
