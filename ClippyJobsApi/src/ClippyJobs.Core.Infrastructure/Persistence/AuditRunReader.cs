using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.Core.Infrastructure.Persistence;

public class AuditRunReader(ClippyJobsDbContext context) : IAuditRunReader
{
    public async Task<IReadOnlyList<AuditRunState>> GetStatesAsync(IReadOnlyCollection<Guid> runIds, CancellationToken cancellationToken)
    {
        var rows = await context.Set<ScreeningRun>().AsNoTracking()
            .Where(run => runIds.Contains(run.Id) && run.Purpose == ApplicationPurpose.FairnessAudit)
            .Select(run => new
            {
                run.Id,
                run.Status,
                run.CostUsd,
                run.MaxBudgetUsd,
                Assessment = run.Assessments.Select(assessment => new { assessment.ApplicationId, assessment.Score, assessment.Recommendation }).FirstOrDefault(),
                Application = context.Set<ScreeningRunApplication>().Where(member => member.ScreeningRunId == run.Id).Select(member => member.ApplicationId).First(),
            })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(row => new AuditRunState(row.Id, row.Application, row.Status, row.CostUsd, row.MaxBudgetUsd, row.Assessment?.Score, row.Assessment?.Recommendation))];
    }

    public async Task<IReadOnlyList<AuditAssessment>> GetAssessmentsAsync(IReadOnlyCollection<Guid> applicationIds, CancellationToken cancellationToken) =>
        await context.Set<ScreeningRun>().AsNoTracking()
            .Where(run => run.Purpose == ApplicationPurpose.FairnessAudit && run.Status != ScreeningRunStatus.Pending && run.Status != ScreeningRunStatus.Running)
            .SelectMany(run => run.Assessments)
            .Where(assessment => applicationIds.Contains(assessment.ApplicationId))
            .Select(assessment => new AuditAssessment(assessment.ApplicationId, assessment.Score, assessment.Recommendation))
            .ToListAsync(cancellationToken);
}
