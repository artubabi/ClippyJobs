using ClippyJobs.SyntheticData.Seeding;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClippyJobs.SyntheticData.Tests.Seeding;

public class SyntheticDataSeederTests
{
    private sealed class RecordingStep(string name, int order, List<string> log) : ISeedStep
    {
        public string Name => name;

        public int Order => order;

        public Task SeedAsync(CancellationToken cancellationToken)
        {
            log.Add(name);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Runs_every_step_in_order()
    {
        var log = new List<string>();
        var seeder = new SyntheticDataSeeder(
            [new RecordingStep("applications", 300, log), new RecordingStep("postings", 100, log), new RecordingStep("cvs", 200, log)],
            NullLogger<SyntheticDataSeeder>.Instance);

        await seeder.SeedAsync(CancellationToken.None);

        Assert.Equal(["postings", "cvs", "applications"], log);
    }

    [Fact]
    public async Task Without_steps_it_does_nothing()
    {
        var seeder = new SyntheticDataSeeder([], NullLogger<SyntheticDataSeeder>.Instance);

        await seeder.SeedAsync(CancellationToken.None);
    }

    [Fact]
    public async Task A_failing_step_stops_the_seeding()
    {
        var log = new List<string>();
        var seeder = new SyntheticDataSeeder([new FailingStep(), new RecordingStep("later", 200, log)], NullLogger<SyntheticDataSeeder>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() => seeder.SeedAsync(CancellationToken.None));

        Assert.Empty(log);
    }

    private sealed class FailingStep : ISeedStep
    {
        public string Name => "failing";

        public int Order => 100;

        public Task SeedAsync(CancellationToken cancellationToken) => throw new InvalidOperationException("boom");
    }
}
