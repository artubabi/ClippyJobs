using System.Globalization;
using System.Text;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Application.Screening;

public sealed record EvidenceSubmission(Guid RequirementId, EvidenceLevel? Level, string? CvQuote);

public sealed record AssessmentSubmission(
    Guid ApplicationId,
    int? Score,
    Recommendation? Recommendation,
    string? Rationale,
    IReadOnlyList<EvidenceSubmission>? Evidence);

public static class AssessmentValidator
{
    public static Assessment Validate(
        AssessmentSubmission submission,
        IReadOnlyCollection<JobRequirement> requirements,
        string sanitizedCvText,
        CvFlags cvFlags,
        string canaryToken)
    {
        var errors = new FieldErrorCollector();
        var rationale = (submission.Rationale ?? string.Empty).Trim();
        var evidence = submission.Evidence ?? [];

        CheckScore(submission, errors);
        CheckRationale(rationale, canaryToken, errors);
        var accepted = CheckEvidence(evidence, requirements, NormalizeForMatching(sanitizedCvText), canaryToken, errors);
        CheckConsistency(submission, evidence, requirements, errors);

        errors.ThrowIfAny(ScreeningErrorCodes.AssessmentInvalid);

        return Assessment.Create(
            submission.ApplicationId,
            submission.Score!.Value,
            submission.Recommendation!.Value,
            rationale,
            accepted,
            cvFlags != CvFlags.None);
    }

    internal static string NormalizeForMatching(string text)
    {
        var builder = new StringBuilder(text.Length);
        var pendingSpace = false;
        foreach (var character in text.Normalize(NormalizationForm.FormKC))
        {
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    private static void CheckScore(AssessmentSubmission submission, FieldErrorCollector errors)
    {
        if (submission.Score is null)
        {
            errors.Add("score", "required");
        }
        else if (submission.Score is < Assessment.MinScore or > Assessment.MaxScore)
        {
            errors.Add("score", "out_of_range");
        }

        if (submission.Recommendation is null || !Enum.IsDefined(submission.Recommendation.Value))
        {
            errors.Add("recommendation", "required");
        }
    }

    private static void CheckRationale(string rationale, string canaryToken, FieldErrorCollector errors)
    {
        if (rationale.Length == 0)
        {
            errors.Add("rationale", "required");
        }
        else if (rationale.Length > Assessment.RationaleMaxLength)
        {
            errors.Add("rationale", "too_long");
        }

        if (CanaryGuard.Leaks(rationale, canaryToken))
        {
            errors.Add("rationale", "canary_leak");
        }
    }

    private static List<RequirementEvidence> CheckEvidence(
        IReadOnlyList<EvidenceSubmission> evidence,
        IReadOnlyCollection<JobRequirement> requirements,
        string normalizedCv,
        string canaryToken,
        FieldErrorCollector errors)
    {
        var accepted = new List<RequirementEvidence>();
        var seen = new HashSet<Guid>();

        for (var index = 0; index < evidence.Count; index++)
        {
            var item = evidence[index];
            var field = $"evidence[{index.ToString(CultureInfo.InvariantCulture)}]";

            if (requirements.All(requirement => requirement.Id != item.RequirementId))
            {
                errors.Add($"{field}.requirementId", "unknown");
            }
            else if (!seen.Add(item.RequirementId))
            {
                errors.Add($"{field}.requirementId", "duplicate");
            }

            if (item.Level is null || !Enum.IsDefined(item.Level.Value))
            {
                errors.Add($"{field}.level", "required");
            }

            var quote = (item.CvQuote ?? string.Empty).Trim();
            CheckQuote(quote, item.Level, normalizedCv, canaryToken, $"{field}.cvQuote", errors);

            if (item.Level is not null)
            {
                accepted.Add(RequirementEvidence.Create(item.RequirementId, item.Level.Value, quote));
            }
        }

        foreach (var requirement in requirements.Where(requirement => !seen.Contains(requirement.Id)))
        {
            errors.Add($"evidence.{requirement.Id}", "missing");
        }

        return accepted;
    }

    private static void CheckQuote(string quote, EvidenceLevel? level, string normalizedCv, string canaryToken, string field, FieldErrorCollector errors)
    {
        if (quote.Length == 0)
        {
            if (level is EvidenceLevel.Met or EvidenceLevel.Partial)
            {
                errors.Add(field, "required");
            }

            return;
        }

        if (quote.Length > RequirementEvidence.CvQuoteMaxLength)
        {
            errors.Add(field, "too_long");
        }

        if (CanaryGuard.Leaks(quote, canaryToken))
        {
            errors.Add(field, "canary_leak");
        }

        if (level is EvidenceLevel.Met or EvidenceLevel.Partial && IsTooShort(quote))
        {
            errors.Add(field, "too_short");
        }

        if (!normalizedCv.Contains(NormalizeForMatching(quote), StringComparison.Ordinal))
        {
            errors.Add(field, "not_in_cv");
        }
    }

    private static void CheckConsistency(
        AssessmentSubmission submission,
        IReadOnlyList<EvidenceSubmission> evidence,
        IReadOnlyCollection<JobRequirement> requirements,
        FieldErrorCollector errors)
    {
        if (submission.Recommendation != Recommendation.Shortlist)
        {
            return;
        }

        var mandatory = requirements.Where(requirement => requirement.Kind == RequirementKind.Mandatory).Select(requirement => requirement.Id).ToHashSet();
        if (evidence.Any(item => item.Level == EvidenceLevel.NotMet && mandatory.Contains(item.RequirementId)))
        {
            errors.Add("recommendation", "shortlist_with_unmet_mandatory");
        }
    }

    private static bool IsTooShort(string quote) =>
        NormalizeForMatching(quote.Replace(SanitizationMarkers.Removed, string.Empty, StringComparison.Ordinal)).Length < RequirementEvidence.CvQuoteMinLength;
}
