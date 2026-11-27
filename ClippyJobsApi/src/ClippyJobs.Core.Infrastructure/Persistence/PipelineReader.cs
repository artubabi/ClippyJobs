using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Core.Domain.Screening;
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

        var latest = await LatestAssessmentsAsync(jobPostingId, cancellationToken);

        return [.. rows.Select(row => new PipelineItem(row.application.Id, row.application.ReferenceNumber.Value, row.CvName.Value, row.application.Stage, row.application.SubmittedAt, row.Flags, latest.GetValueOrDefault(row.application.Id)))];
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

    private async Task<Dictionary<Guid, AssessmentSummary>> LatestAssessmentsAsync(Guid jobPostingId, CancellationToken cancellationToken)
    {
        var rows = await context.Set<Assessment>().AsNoTracking()
            .Join(context.Set<ScreeningRun>().Where(run => run.JobPostingId == jobPostingId && run.Purpose == ApplicationPurpose.Recruitment), assessment => assessment.ScreeningRunId, run => run.Id, (assessment, run) => new { assessment.ApplicationId, assessment.ScreeningRunId, assessment.Score, assessment.Recommendation, assessment.RequiresHumanReview, run.CreatedAt })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(row => row.ApplicationId)
            .ToDictionary(
                group => group.Key,
                group =>
                {
                    var latest = group.OrderByDescending(row => row.CreatedAt).First();
                    return new AssessmentSummary(latest.ScreeningRunId, latest.Score, latest.Recommendation, latest.RequiresHumanReview);
                });
    }
}
