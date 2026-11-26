namespace ClippyJobs.SyntheticData.Seeding;

public interface ISeedStep
{
    string Name { get; }

    int Order { get; }

    Task SeedAsync(CancellationToken cancellationToken);
}
