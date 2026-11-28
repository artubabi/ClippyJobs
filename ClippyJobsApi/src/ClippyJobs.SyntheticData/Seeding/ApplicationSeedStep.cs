using ClippyJobs.Core.Application.Applications;
using ClippyJobs.Core.Application.JobPostings;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.SyntheticData.Postings;
using Microsoft.Extensions.Logging;

namespace ClippyJobs.SyntheticData.Seeding;

public sealed class ApplicationSeedStep(
    JobPostingService postings,
    ApplicationSubmissionService submission,
    ICandidateRepository candidates,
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
            var posting = existing.SingleOrDefault(summary => summary.Title == demo.Title && summary.Status == JobStatus.Published);
            if (posting is null)
            {
                continue;
            }

            foreach (var cvName in DemoApplicationPlan.CvNamesFor(demo.Role))
            {
                await SubmitIfMissingAsync(posting.Id, cvName, cancellationToken);
            }

            logger.LogInformation("Demo applications of {Title} are in place", demo.Title);
        }
    }

    private async Task SubmitIfMissingAsync(Guid postingId, string cvName, CancellationToken cancellationToken)
    {
        var candidate = await candidates.GetByCvNameAsync(CvName.Create(cvName), cancellationToken);
        if (candidate is not null && await applications.ExistsAnyAsync(candidate.Id, postingId, cancellationToken))
        {
            return;
        }

        try
        {
            await submission.ApplyAsync(postingId, cvName, ApplicationPurpose.Recruitment, cancellationToken);
        }
        catch (ConflictException exception) when (exception.Code == ApplicationErrorCodes.AlreadySubmitted)
        {
        }
    }
}
