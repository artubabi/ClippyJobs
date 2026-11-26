using ClippyJobs.Core.Application.JobPostings;
using ClippyJobs.SyntheticData.Postings;
using Microsoft.Extensions.Logging;

namespace ClippyJobs.SyntheticData.Seeding;

public sealed class JobPostingSeedStep(JobPostingService postings, ILogger<JobPostingSeedStep> logger) : ISeedStep
{
    public string Name => "job postings";

    public int Order => 100;

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var existingTitles = (await postings.ListAsync(null, cancellationToken)).Select(posting => posting.Title).ToHashSet(StringComparer.Ordinal);

        foreach (var posting in SyntheticJobPostingFactory.Create().Where(posting => !existingTitles.Contains(posting.Title)))
        {
            var created = await postings.CreateAsync(new CreateJobPostingRequest(posting.Title, posting.Description), cancellationToken);
            foreach (var requirement in posting.Requirements)
            {
                await postings.AddRequirementAsync(created.Id, new AddRequirementRequest(requirement.Description, requirement.Kind, requirement.Weight), cancellationToken);
            }

            await postings.PublishAsync(created.Id, cancellationToken);
            logger.LogInformation("Created and published job posting {Title}", posting.Title);
        }
    }
}
