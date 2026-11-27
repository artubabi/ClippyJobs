using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.Core.Infrastructure.Persistence;

public class ScreeningReader(ClippyJobsDbContext context) : IScreeningReader
{
    public async Task<IReadOnlyList<ScreeningRunSummary>> ListRunsByPostingAsync(Guid jobPostingId, CancellationToken cancellationToken)
    {
        var rows = await context.Set<ScreeningRun>().AsNoTracking()
            .Where(run => run.JobPostingId == jobPostingId && run.Purpose == ApplicationPurpose.Recruitment)
            .Select(run => new
            {
                run.Id,
                run.Mode,
                run.Status,
                run.RequestedCount,
                run.Turns,
                run.CostUsd,
                run.CreatedAt,
                run.FinishedAt,
                Total = context.Set<ScreeningRunApplication>().Count(member => member.ScreeningRunId == run.Id),
                Assessed = run.Assessments.Count,
                HasProposal = run.Proposal != null,
            })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(row => new ScreeningRunSummary(row.Id, row.Mode, row.Status, row.RequestedCount, row.Total, row.Assessed, row.HasProposal, row.Turns, row.CostUsd, row.CreatedAt, row.FinishedAt))];
    }

    public async Task<IReadOnlyList<ScreeningApplicationInfo>> GetApplicationInfoAsync(IReadOnlyCollection<Guid> applicationIds, CancellationToken cancellationToken)
    {
        var rows = await context.Set<JobApplication>().AsNoTracking()
            .Where(application => applicationIds.Contains(application.Id) && application.Purpose == ApplicationPurpose.Recruitment)
            .Join(context.Set<Candidate>(), application => application.CandidateId, candidate => candidate.Id, (application, candidate) => new { application, candidate.CvName, candidate.CvDocument.Flags })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(row => new ScreeningApplicationInfo(row.application.Id, row.application.ReferenceNumber.Value, row.CvName.Value, row.Flags))];
    }
}
