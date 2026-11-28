using ClippyJobs.Common.Abstractions;
using ClippyJobs.Common.Abstractions.Exceptions;

namespace ClippyJobs.Core.Domain.Screening;

public class Assessment : Entity<Guid>, IAggregateMember
{
    public const int MinScore = 0;
    public const int MaxScore = 100;
    public const int RationaleMaxLength = 4000;

    private readonly List<RequirementEvidence> _evidence = [];

    private Assessment()
        : base(Guid.Empty)
    {
        Rationale = string.Empty;
    }

    private Assessment(Guid applicationId, int score, Recommendation recommendation, string rationale, bool requiresHumanReview)
        : base(Guid.NewGuid())
    {
        ApplicationId = applicationId;
        Score = score;
        Recommendation = recommendation;
        Rationale = rationale;
        RequiresHumanReview = requiresHumanReview;
    }

    public Guid ScreeningRunId { get; private set; }

    public Guid ApplicationId { get; private set; }

    public int Score { get; private set; }

    public Recommendation Recommendation { get; private set; }

    public string Rationale { get; private set; }

    public bool RequiresHumanReview { get; private set; }

    public IReadOnlyCollection<RequirementEvidence> Evidence => [.. _evidence];

    public static Assessment Create(
        Guid applicationId,
        int score,
        Recommendation recommendation,
        string rationale,
        IEnumerable<RequirementEvidence> evidence,
        bool requiresHumanReview)
    {
        var errors = new FieldErrorCollector();
        if (score is < MinScore or > MaxScore)
        {
            errors.Add("score", "out_of_range");
        }

        if (!Enum.IsDefined(recommendation))
        {
            errors.Add("recommendation", "required");
        }

        var trimmed = rationale.Trim();
        if (trimmed.Length == 0)
        {
            errors.Add("rationale", "required");
        }
        else if (trimmed.Length > RationaleMaxLength)
        {
            errors.Add("rationale", "too_long");
        }

        errors.ThrowIfAny(ScreeningErrorCodes.AssessmentInvalid);

        var assessment = new Assessment(applicationId, score, recommendation, trimmed, requiresHumanReview);
        foreach (var item in evidence)
        {
            item.AssignTo(assessment.Id);
            assessment._evidence.Add(item);
        }

        return assessment;
    }

    internal void AssignTo(Guid screeningRunId) => ScreeningRunId = screeningRunId;
}
