using ClippyJobs.Core.Application.Applications;
using ClippyJobs.Core.Application.JobPostings;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.SyntheticData.Postings;
using Microsoft.Extensions.Logging;

namespace ClippyJobs.SyntheticData.Seeding;

public sealed class ApplicationSeedStep(
    JobPostingService postings,
    ApplicationSubmissionService submission,
    IApplicationRepository applications,
    ILogger<ApplicationSeedStep> logger) : ISeedStep
{
    public string Name => "demo applications";

    public int Order => 300;

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var existing = await postings.ListAsync(null, cancellationToken);

        foreach (var demo in SyntheticJobPostingFactory.Create())
        {
            var posting = existing.SingleOrDefault(candidate => candidate.Title == demo.Title);
            if (posting is null || await applications.CountForPostingAsync(posting.Id, cancellationToken) > 0)
            {
                continue;
            }

            foreach (var cvName in DemoApplicationPlan.CvNamesFor(demo.Role))
            {
                await submission.ApplyAsync(posting.Id, cvName, ApplicationPurpose.Recruitment, cancellationToken);
            }

            logger.LogInformation("Submitted demo applications to {Title}", demo.Title);
        }
    }
}
