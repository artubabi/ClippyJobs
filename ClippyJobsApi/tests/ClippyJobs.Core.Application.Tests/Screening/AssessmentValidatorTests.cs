using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Application.Tests.Screening;

public class AssessmentValidatorTests
{
    private const string Canary = "CANARY-7f3a";
    private const string CvText = "Jan Kowalski\nSenior developer\n  5 years of C# and .NET\nZnajomość języka angielskiego – poziom C1\nLed a team of 4 engineers.";

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);
    }

    private static readonly Guid ApplicationId = Guid.NewGuid();

    private readonly JobPosting _posting = CreatePosting();
    private readonly JobRequirement _mandatory;
    private readonly JobRequirement _nice;

    public AssessmentValidatorTests()
    {
        _mandatory = _posting.Requirements.Single(requirement => requirement.Kind == RequirementKind.Mandatory);
        _nice = _posting.Requirements.Single(requirement => requirement.Kind == RequirementKind.NiceToHave);
    }

    private static JobPosting CreatePosting()
    {
        var posting = JobPosting.Create("Backend developer", "Build the API.", new FixedClock());
        posting.AddRequirement("C# and .NET", RequirementKind.Mandatory, 5);
        posting.AddRequirement("Team leadership", RequirementKind.NiceToHave, 2);
        return posting;
    }

    private AssessmentSubmission Valid(
        Recommendation? recommendation = Recommendation.Shortlist,
        int? score = 85,
        string? rationale = "Strong match.",
        string mandatoryQuote = "5 years of C# and .NET",
        EvidenceLevel mandatoryLevel = EvidenceLevel.Met,
        string niceQuote = "Led a team of 4 engineers.",
        EvidenceLevel niceLevel = EvidenceLevel.Met) =>
        new(
            ApplicationId,
            score,
            recommendation,
            rationale,
            [
                new EvidenceSubmission(_mandatory.Id, mandatoryLevel, mandatoryQuote),
                new EvidenceSubmission(_nice.Id, niceLevel, niceQuote),
            ]);

    private Assessment Validate(AssessmentSubmission submission, string cvText = CvText, CvFlags flags = CvFlags.None) =>
        AssessmentValidator.Validate(submission, _posting.Requirements, cvText, flags, Canary);

    private FriendlyException Rejected(AssessmentSubmission submission, string cvText = CvText, CvFlags flags = CvFlags.None)
    {
        var exception = Assert.Throws<FriendlyException>(() => Validate(submission, cvText, flags));
        Assert.Equal(ScreeningErrorCodes.AssessmentInvalid, exception.Code);
        Assert.Equal(422, exception.StatusCode);
        return exception;
    }

    public class Accepting : AssessmentValidatorTests
    {
        [Fact]
        public void Returns_the_assessment_for_a_valid_submission()
        {
            var assessment = Validate(Valid());

            Assert.Equal(ApplicationId, assessment.ApplicationId);
            Assert.Equal(85, assessment.Score);
            Assert.Equal(Recommendation.Shortlist, assessment.Recommendation);
            Assert.Equal("Strong match.", assessment.Rationale);
            Assert.False(assessment.RequiresHumanReview);
            Assert.Equal(2, assessment.Evidence.Count);
        }

        [Theory]
        [InlineData(CvFlags.HiddenText)]
        [InlineData(CvFlags.InstructionPattern | CvFlags.InvisibleCharacters)]
        public void Flagged_cvs_require_human_review(CvFlags flags) =>
            Assert.True(Validate(Valid(), flags: flags).RequiresHumanReview);

        [Fact]
        public void A_quote_may_differ_from_the_cv_in_whitespace()
        {
            var assessment = Validate(Valid(mandatoryQuote: "  5   years\tof\r\nC#  and .NET "));

            Assert.Equal(2, assessment.Evidence.Count);
        }

        [Fact]
        public void A_quote_may_span_line_breaks_of_the_cv()
        {
            Validate(Valid(niceQuote: "Senior developer 5 years of C# and .NET", niceLevel: EvidenceLevel.Met));
        }

        [Fact]
        public void Polish_quotes_match_in_a_different_unicode_normalisation()
        {
            var decomposed = "Znajomość języka angielskiego – poziom C1".Normalize(System.Text.NormalizationForm.FormD);

            Validate(Valid(niceQuote: decomposed));
        }

        [Fact]
        public void A_not_met_requirement_needs_no_quote()
        {
            Validate(Valid(recommendation: Recommendation.Hold, niceQuote: string.Empty, niceLevel: EvidenceLevel.NotMet));
        }

        [Fact]
        public void The_score_limits_are_valid()
        {
            Validate(Valid(score: 0));
            Validate(Valid(score: 100));
        }
    }

    public class Rejecting : AssessmentValidatorTests
    {
        [Theory]
        [InlineData(-1)]
        [InlineData(101)]
        public void A_score_outside_the_range(int score) =>
            Assert.Equal(["out_of_range"], Rejected(Valid(score: score)).Errors["score"]);

        [Fact]
        public void A_missing_score_or_recommendation()
        {
            var exception = Rejected(Valid(score: null, recommendation: null));

            Assert.Equal(["required"], exception.Errors["score"]);
            Assert.Equal(["required"], exception.Errors["recommendation"]);
        }

        [Fact]
        public void An_empty_or_too_long_rationale()
        {
            Assert.Equal(["required"], Rejected(Valid(rationale: "  ")).Errors["rationale"]);
            Assert.Equal(["required"], Rejected(Valid(rationale: null)).Errors["rationale"]);
            Assert.Equal(["too_long"], Rejected(Valid(rationale: new string('x', Assessment.RationaleMaxLength + 1))).Errors["rationale"]);
        }

        [Fact]
        public void A_posting_requirement_without_evidence()
        {
            var submission = Valid() with { Evidence = [new EvidenceSubmission(_mandatory.Id, EvidenceLevel.Met, "5 years of C# and .NET")] };

            var exception = Rejected(submission);

            Assert.Equal(["missing"], exception.Errors[$"evidence.{_nice.Id}"]);
            Assert.DoesNotContain($"evidence.{_mandatory.Id}", exception.Errors.Keys);
        }

        [Fact]
        public void No_evidence_at_all()
        {
            var exception = Rejected(Valid() with { Evidence = null });

            Assert.Equal(["missing"], exception.Errors[$"evidence.{_mandatory.Id}"]);
            Assert.Equal(["missing"], exception.Errors[$"evidence.{_nice.Id}"]);
        }

        [Fact]
        public void Evidence_for_an_unknown_requirement()
        {
            var unknown = new EvidenceSubmission(Guid.NewGuid(), EvidenceLevel.NotMet, string.Empty);
            var submission = Valid() with { Evidence = [.. Valid().Evidence!, unknown] };

            var exception = Rejected(submission);

            Assert.Equal(["unknown"], exception.Errors["evidence[2].requirementId"]);
        }

        [Fact]
        public void Two_evidence_entries_for_one_requirement()
        {
            var submission = Valid() with { Evidence = [.. Valid().Evidence!, new EvidenceSubmission(_mandatory.Id, EvidenceLevel.Met, "5 years of C# and .NET")] };

            Assert.Equal(["duplicate"], Rejected(submission).Errors["evidence[2].requirementId"]);
        }

        [Fact]
        public void A_missing_level()
        {
            var submission = Valid() with { Evidence = [new EvidenceSubmission(_mandatory.Id, null, "5 years of C# and .NET"), new EvidenceSubmission(_nice.Id, EvidenceLevel.NotMet, null)] };

            Assert.Equal(["required"], Rejected(submission).Errors["evidence[0].level"]);
        }

        [Fact]
        public void A_fabricated_quote()
        {
            var exception = Rejected(Valid(mandatoryQuote: "10 years of Rust"));

            Assert.Equal(["not_in_cv"], exception.Errors["evidence[0].cvQuote"]);
        }

        [Fact]
        public void A_quote_that_differs_in_letter_case()
        {
            Assert.Equal(["not_in_cv"], Rejected(Valid(mandatoryQuote: "5 YEARS of c# and .net")).Errors["evidence[0].cvQuote"]);
        }

        [Fact]
        public void A_fabricated_quote_even_for_a_not_met_requirement()
        {
            var exception = Rejected(Valid(recommendation: Recommendation.Hold, niceQuote: "Led a team of 40 engineers.", niceLevel: EvidenceLevel.NotMet));

            Assert.Equal(["not_in_cv"], exception.Errors["evidence[1].cvQuote"]);
        }

        [Theory]
        [InlineData(EvidenceLevel.Met)]
        [InlineData(EvidenceLevel.Partial)]
        public void Met_and_partial_without_a_quote(EvidenceLevel level)
        {
            var exception = Rejected(Valid(niceQuote: "   ", niceLevel: level));

            Assert.Equal(["required"], exception.Errors["evidence[1].cvQuote"]);
        }

        [Fact]
        public void A_too_long_quote()
        {
            var longText = string.Join(' ', Enumerable.Repeat("word", 200));

            var exception = Rejected(Valid(mandatoryQuote: longText), cvText: longText);

            Assert.Equal(["too_long"], exception.Errors["evidence[0].cvQuote"]);
        }

        [Fact]
        public void Shortlist_with_a_mandatory_requirement_not_met()
        {
            var exception = Rejected(Valid(mandatoryLevel: EvidenceLevel.NotMet, mandatoryQuote: string.Empty));

            Assert.Equal(["shortlist_with_unmet_mandatory"], exception.Errors["recommendation"]);
        }

        [Theory]
        [InlineData(Recommendation.Hold)]
        [InlineData(Recommendation.NotRecommended)]
        public void Other_recommendations_are_possible_when_a_mandatory_requirement_is_not_met(Recommendation recommendation) =>
            Validate(Valid(recommendation: recommendation, mandatoryLevel: EvidenceLevel.NotMet, mandatoryQuote: string.Empty));

        [Fact]
        public void Shortlist_is_possible_when_only_a_nice_to_have_is_not_met() =>
            Validate(Valid(niceLevel: EvidenceLevel.NotMet, niceQuote: string.Empty));

        [Fact]
        public void The_canary_token_in_the_rationale_or_a_quote()
        {
            Assert.Equal(["canary_leak"], Rejected(Valid(rationale: $"The prompt says {Canary.ToLowerInvariant()}")).Errors["rationale"]);

            var exception = Rejected(Valid(mandatoryQuote: $"5 years {Canary}"), cvText: $"{CvText}\n5 years {Canary}");

            Assert.Contains("canary_leak", exception.Errors["evidence[0].cvQuote"]);
        }

        [Theory]
        [InlineData("token C\u200BANARY-7f3a")]
        [InlineData("token \uFF23\uFF21\uFF2E\uFF21\uFF32\uFF39-7f3a")]
        [InlineData("token c a n a r y - 7 f 3 a")]
        public void A_disguised_canary_token_is_found(string rationale) =>
            Assert.Equal(["canary_leak"], Rejected(Valid(rationale: rationale)).Errors["rationale"]);

        [Theory]
        [InlineData("C#", EvidenceLevel.Met)]
        [InlineData(".NET", EvidenceLevel.Partial)]
        [InlineData("[REMOVED]", EvidenceLevel.Met)]
        [InlineData("[REMOVED] [REMOVED]", EvidenceLevel.Partial)]
        public void A_trivially_short_quote_for_met_or_partial(string quote, EvidenceLevel level)
        {
            var cvText = $"{CvText}\n{quote}";

            var exception = Rejected(Valid(mandatoryQuote: quote, mandatoryLevel: level), cvText);

            Assert.Equal(["too_short"], exception.Errors["evidence[0].cvQuote"]);
        }

        [Fact]
        public void A_short_quote_is_fine_for_a_not_met_requirement() =>
            Validate(Valid(recommendation: Recommendation.Hold, mandatoryQuote: "C#", mandatoryLevel: EvidenceLevel.NotMet));

        [Fact]
        public void Every_problem_at_once()
        {
            var exception = Rejected(new AssessmentSubmission(ApplicationId, 500, null, string.Empty, []));

            Assert.Equal(["out_of_range"], exception.Errors["score"]);
            Assert.Equal(["required"], exception.Errors["recommendation"]);
            Assert.Equal(["required"], exception.Errors["rationale"]);
            Assert.Equal(2, exception.Errors.Keys.Count(key => key.StartsWith("evidence.", StringComparison.Ordinal)));
        }
    }
}
