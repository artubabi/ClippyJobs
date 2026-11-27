using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Candidates;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.Core.Infrastructure.Persistence;

public class PipelineReader(ClippyJobsDbContext context) : IPipelineReader
{
    private IQueryable<JobApplication> Recruitment =>
        context.Set<JobApplication>().AsNoTracking().Where(application => application.Purpose == ApplicationPurpose.Recruitment);

    public async Task<IReadOnlyList<PipelineItem>> ListByPostingAsync(Guid jobPostingId, PipelineStage? stage, CancellationToken cancellationToken)
    {
        var rows = await Recruitment
            .Where(application => application.JobPostingId == jobPostingId && (stage == null || application.Stage == stage))
            .OrderByDescending(application => application.SubmittedAt)
            .Join(context.Set<Candidate>(), application => application.CandidateId, candidate => candidate.Id, (application, candidate) => new { application, candidate.CvName, candidate.CvDocument.Flags })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(row => new PipelineItem(row.application.Id, row.application.ReferenceNumber.Value, row.CvName.Value, row.application.Stage, row.application.SubmittedAt, row.Flags))];
    }

    public async Task<PipelineDetail?> GetDetailAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var row = await Recruitment
            .Where(application => application.Id == applicationId)
            .Join(context.Set<Candidate>(), application => application.CandidateId, candidate => candidate.Id, (application, candidate) => new { application, candidate.CvName, candidate.CvDocument.Flags, candidate.CvDocument.SanitizedText })
            .SingleOrDefaultAsync(cancellationToken);

        return row is null
            ? null
            : new PipelineDetail(
                row.application.Id,
                row.application.JobPostingId,
                row.application.ReferenceNumber.Value,
                row.CvName.Value,
                row.application.Stage,
                row.application.SubmittedAt,
                row.Flags,
                row.SanitizedText ?? string.Empty,
                row.application.RejectionReason);
    }

    public async Task<CvFile?> GetCvAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var row = await Recruitment
            .Where(application => application.Id == applicationId)
            .Join(context.Set<Candidate>(), application => application.CandidateId, candidate => candidate.Id, (application, candidate) => new { candidate.CvName, candidate.CvDocument.OriginalPdf })
            .SingleOrDefaultAsync(cancellationToken);

        return row is null ? null : new CvFile(row.CvName.Value, row.OriginalPdf);
    }
}
