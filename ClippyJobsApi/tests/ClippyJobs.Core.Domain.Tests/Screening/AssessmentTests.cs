using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Domain.Tests.Screening;

public class AssessmentTests
{
    [Fact]
    public void Creates_an_assessment_with_its_evidence()
    {
        var requirementId = Guid.NewGuid();
        var applicationId = Guid.NewGuid();

        var assessment = Assessment.Create(applicationId, 73, Recommendation.Hold, "  Reasonable.  ", [RequirementEvidence.Create(requirementId, EvidenceLevel.Partial, "5 years")], true);

        Assert.Equal(applicationId, assessment.ApplicationId);
        Assert.Equal(73, assessment.Score);
        Assert.Equal(Recommendation.Hold, assessment.Recommendation);
        Assert.Equal("Reasonable.", assessment.Rationale);
        Assert.True(assessment.RequiresHumanReview);
        var evidence = Assert.Single(assessment.Evidence);
        Assert.Equal(requirementId, evidence.RequirementId);
        Assert.Equal(assessment.Id, evidence.AssessmentId);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Rejects_a_score_outside_0_to_100(int score)
    {
        var exception = Assert.Throws<FriendlyException>(() => Assessment.Create(Guid.NewGuid(), score, Recommendation.Hold, "ok", [], false));

        Assert.Equal(ScreeningErrorCodes.AssessmentInvalid, exception.Code);
        Assert.Equal(["out_of_range"], exception.Errors["score"]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void Accepts_the_score_limits(int score) =>
        Assert.Equal(score, Assessment.Create(Guid.NewGuid(), score, Recommendation.Hold, "ok", [], false).Score);

    [Fact]
    public void Rejects_an_empty_or_too_long_rationale()
    {
        Assert.Equal(["required"], Assert.Throws<FriendlyException>(() => Assessment.Create(Guid.NewGuid(), 1, Recommendation.Hold, "  ", [], false)).Errors["rationale"]);
        Assert.Equal(["too_long"], Assert.Throws<FriendlyException>(() => Assessment.Create(Guid.NewGuid(), 1, Recommendation.Hold, new string('x', 4001), [], false)).Errors["rationale"]);
    }

    [Fact]
    public void Rejects_an_undefined_recommendation()
    {
        var exception = Assert.Throws<FriendlyException>(() => Assessment.Create(Guid.NewGuid(), 1, (Recommendation)99, "ok", [], false));

        Assert.Equal(["required"], exception.Errors["recommendation"]);
    }
}
