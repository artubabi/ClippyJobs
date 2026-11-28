using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Application.Screening;

internal static class AssessmentMapper
{
    public static AssessmentDto ToDto(
        Assessment assessment,
        string referenceNumber,
        string cvName,
        IReadOnlyList<string> flags,
        IReadOnlyDictionary<Guid, JobRequirement> requirements) =>
        new(
            assessment.ScreeningRunId,
            assessment.ApplicationId,
            referenceNumber,
            cvName,
            assessment.Score,
            assessment.Recommendation,
            assessment.Rationale,
            assessment.RequiresHumanReview,
            flags,
            [.. assessment.Evidence.Select(evidence => ToEvidence(evidence, requirements))]);

    public static Dictionary<Guid, JobRequirement> RequirementsOf(JobPosting? posting) =>
        posting?.Requirements.ToDictionary(requirement => requirement.Id) ?? [];

    private static EvidenceDto ToEvidence(RequirementEvidence evidence, IReadOnlyDictionary<Guid, JobRequirement> requirements) =>
        requirements.TryGetValue(evidence.RequirementId, out var requirement)
            ? new EvidenceDto(evidence.RequirementId, requirement.Description, requirement.Kind, evidence.Level, evidence.CvQuote)
            : new EvidenceDto(evidence.RequirementId, string.Empty, null, evidence.Level, evidence.CvQuote);
}
