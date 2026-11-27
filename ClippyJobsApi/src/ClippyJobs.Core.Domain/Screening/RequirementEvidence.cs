using ClippyJobs.Core.Domain.Abstractions;

namespace ClippyJobs.Core.Domain.Screening;

public class RequirementEvidence : Entity<Guid>
{
    public const int CvQuoteMinLength = 10;
    public const int CvQuoteMaxLength = 500;

    private RequirementEvidence()
        : base(Guid.Empty)
    {
        CvQuote = string.Empty;
    }

    private RequirementEvidence(Guid requirementId, EvidenceLevel level, string cvQuote)
        : base(Guid.NewGuid())
    {
        RequirementId = requirementId;
        Level = level;
        CvQuote = cvQuote;
    }

    public Guid AssessmentId { get; private set; }

    public Guid RequirementId { get; private set; }

    public EvidenceLevel Level { get; private set; }

    public string CvQuote { get; private set; }

    public static RequirementEvidence Create(Guid requirementId, EvidenceLevel level, string cvQuote) =>
        new(requirementId, level, cvQuote);

    internal void AssignTo(Guid assessmentId) => AssessmentId = assessmentId;
}
