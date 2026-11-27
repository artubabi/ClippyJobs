using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.Core.Infrastructure.Persistence;

public class ScreeningCvReader(ClippyJobsDbContext context) : IScreeningCvReader
{
    public async Task<ScreeningCv?> GetCvAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var row = await context.Set<JobApplication>().AsNoTracking()
            .Where(application => application.Id == applicationId)
            .Join(context.Set<Candidate>(), application => application.CandidateId, candidate => candidate.Id, (application, candidate) => new { candidate.CvDocument.SanitizedText, candidate.CvDocument.Flags })
            .SingleOrDefaultAsync(cancellationToken);

        return row is null ? null : new ScreeningCv(row.SanitizedText ?? string.Empty, row.Flags);
    }
}
