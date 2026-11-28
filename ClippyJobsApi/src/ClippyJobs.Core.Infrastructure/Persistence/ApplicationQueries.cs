using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.Core.Infrastructure.Persistence;

internal static class ApplicationQueries
{
    // Applications stay in their stage until the agent submits an assessment, so members of a run that is still going are excluded.
    public static IQueryable<JobApplication> NotInUnfinishedRun(this IQueryable<JobApplication> applications, DbContext context) =>
        applications.Where(application => !(from member in context.Set<ScreeningRunApplication>()
                                            join run in context.Set<ScreeningRun>() on member.ScreeningRunId equals run.Id
                                            where member.ApplicationId == application.Id && (run.Status == ScreeningRunStatus.Pending || run.Status == ScreeningRunStatus.Running)
                                            select member).Any());
}
