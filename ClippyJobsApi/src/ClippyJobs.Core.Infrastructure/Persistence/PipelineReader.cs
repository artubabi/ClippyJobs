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

    public async Task<Assessment?> GetLatestAssessmentAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var rows = await AssessmentRowsAsync(AssessmentsOf(applicationId), RecruitmentRuns, cancellationToken);
        if (rows.Count == 0)
        {
            return null;
        }

        var latest = Latest(rows);
        return await context.Set<Assessment>().AsNoTracking()
            .Include(assessment => assessment.Evidence)
            .SingleAsync(assessment => assessment.Id == latest.AssessmentId, cancellationToken);
    }

    public Task<bool> HasAssessmentAsync(Guid applicationId, CancellationToken cancellationToken) =>
        AssessmentRows(AssessmentsOf(applicationId), RecruitmentRuns).AnyAsync(cancellationToken);

    private IQueryable<Assessment> AssessmentsOf(Guid applicationId) =>
        context.Set<Assessment>().Where(assessment => assessment.ApplicationId == applicationId);

    private IQueryable<ScreeningRun> RecruitmentRuns =>
        context.Set<ScreeningRun>().Where(run => run.Purpose == ApplicationPurpose.Recruitment);

    private async Task<Dictionary<Guid, AssessmentSummary>> LatestAssessmentsAsync(Guid jobPostingId, CancellationToken cancellationToken)
    {
        var rows = await AssessmentRowsAsync(context.Set<Assessment>(), RecruitmentRuns.Where(run => run.JobPostingId == jobPostingId), cancellationToken);

        return rows
            .GroupBy(row => row.ApplicationId)
            .ToDictionary(
                group => group.Key,
                group =>
                {
                    var latest = Latest(group);
                    return new AssessmentSummary(latest.ScreeningRunId, latest.Score, latest.Recommendation, latest.RequiresHumanReview);
                });
    }

    private static async Task<List<AssessmentRow>> AssessmentRowsAsync(IQueryable<Assessment> assessments, IQueryable<ScreeningRun> runs, CancellationToken cancellationToken) =>
        await AssessmentRows(assessments, runs).ToListAsync(cancellationToken);

    // Only assessments of Recruitment runs count, for the latest assessment as well as for whether one exists.
    private static IQueryable<AssessmentRow> AssessmentRows(IQueryable<Assessment> assessments, IQueryable<ScreeningRun> runs) =>
        assessments.AsNoTracking()
            .Join(runs, assessment => assessment.ScreeningRunId, run => run.Id, (assessment, run) => new AssessmentRow(assessment.Id, assessment.ApplicationId, assessment.ScreeningRunId, assessment.Score, assessment.Recommendation, assessment.RequiresHumanReview, run.CreatedAt));

    // The card (list) and the drawer (detail) must pick the same assessment, so both go through this.
    private static AssessmentRow Latest(IEnumerable<AssessmentRow> rows) =>
        rows.OrderByDescending(row => row.RunCreatedAt).ThenByDescending(row => row.ScreeningRunId).First();

    private sealed record AssessmentRow(Guid AssessmentId, Guid ApplicationId, Guid ScreeningRunId, int Score, Recommendation Recommendation, bool RequiresHumanReview, DateTimeOffset RunCreatedAt);
}
