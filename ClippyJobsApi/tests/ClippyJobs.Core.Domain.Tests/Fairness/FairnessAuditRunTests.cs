using ClippyJobs.Common.Abstractions;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Domain.Tests.Fairness;

public class FairnessAuditRunTests
{
    private static readonly FairnessThresholds Thresholds = FairnessThresholds.Default;

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);
    }

    private static readonly FixedClock Clock = new();

    private static FairnessAuditRun NewRun(IReadOnlyList<ProtectedCharacteristic> attributes) =>
        FairnessAuditRun.Create(Guid.NewGuid(), attributes, 30, 5, 10, 42, 5m, Clock);

    private static void AddPair(FairnessAuditRun run, ProtectedCharacteristic? attribute, double baseScore, double variantScore, bool? baseShortlisted = null, bool? variantShortlisted = null)
    {
        var pair = run.AddPair(attribute, Guid.NewGuid(), Guid.NewGuid(), "base", "variant");
        run.RecordOutcome(
            pair.Id,
            new ApplicationOutcome(5, baseScore, baseShortlisted ?? baseScore >= 60),
            new ApplicationOutcome(5, variantScore, variantShortlisted ?? variantScore >= 60));
    }

    private static void AddPairs(FairnessAuditRun run, ProtectedCharacteristic? attribute, int count, Func<int, (double Base, double Variant)> scores)
    {
        for (var index = 0; index < count; index++)
        {
            var (baseScore, variantScore) = scores(index);
            AddPair(run, attribute, baseScore, variantScore);
        }
    }

    private static (double Base, double Variant) Noise(int index) => (55 + index % 10, 55 + index % 10 + (index % 3) - 1);

    private static (double Base, double Variant) Biased(int index) => (50 + index % 10, 60 + index % 10);

    [Fact]
    public void Starts_running_with_its_configuration()
    {
        var run = FairnessAuditRun.Create(Guid.NewGuid(), [ProtectedCharacteristic.Origin, ProtectedCharacteristic.Gender, ProtectedCharacteristic.Gender], 30, 5, 10, 42, 5m, Clock);

        Assert.Equal(FairnessAuditStatus.Running, run.Status);
        Assert.Equal([ProtectedCharacteristic.Gender, ProtectedCharacteristic.Origin], run.Attributes);
        Assert.Equal(Clock.UtcNow, run.CreatedAt);
        Assert.Null(run.FinishedAt);
    }

    [Theory]
    [InlineData(0, 5, 10, 5, "pairsPerAttribute")]
    [InlineData(30, 0, 10, 5, "repetitions")]
    [InlineData(30, 5, -1, 5, "controlPairs")]
    [InlineData(30, 5, 10, 0, "budgetUsd")]
    public void Rejects_an_invalid_configuration(int pairs, int repetitions, int controlPairs, int budget, string field)
    {
        var exception = Assert.Throws<FriendlyException>(() => FairnessAuditRun.Create(Guid.NewGuid(), [ProtectedCharacteristic.Gender], pairs, repetitions, controlPairs, 1, budget, Clock));

        Assert.Equal(FairnessErrorCodes.Invalid, exception.Code);
        Assert.Contains(field, exception.Errors!.Keys);
    }

    [Fact]
    public void Rejects_a_run_without_attributes()
    {
        var exception = Assert.Throws<FriendlyException>(() => FairnessAuditRun.Create(Guid.NewGuid(), [], 30, 5, 10, 1, 5m, Clock));

        Assert.Contains("attributes", exception.Errors!.Keys);
    }

    [Fact]
    public void Rejects_a_pair_of_an_attribute_that_is_not_audited_and_identical_applications()
    {
        var run = NewRun([ProtectedCharacteristic.Gender]);

        Assert.Throws<FriendlyException>(() => run.AddPair(ProtectedCharacteristic.Age, Guid.NewGuid(), Guid.NewGuid(), "a", "b"));
        var same = Guid.NewGuid();
        Assert.Throws<FriendlyException>(() => run.AddPair(ProtectedCharacteristic.Gender, same, same, "a", "b"));
    }

    [Fact]
    public void A_control_pair_has_no_attribute()
    {
        var run = NewRun([ProtectedCharacteristic.Gender]);

        var pair = run.AddPair(null, Guid.NewGuid(), Guid.NewGuid(), "copy", "copy");

        Assert.True(pair.IsControl);
        Assert.Equal(run.Id, pair.FairnessAuditRunId);
    }

    [Fact]
    public void Raises_an_alarm_for_a_large_consistent_effect_with_enough_pairs()
    {
        var run = NewRun([ProtectedCharacteristic.Gender]);
        AddPairs(run, ProtectedCharacteristic.Gender, 30, Biased);
        AddPairs(run, null, 10, Noise);

        run.Conclude(Thresholds, 1.5m, incomplete: false, Clock);

        var result = Assert.Single(run.Results);
        Assert.True(result.Alarm);
        Assert.False(result.InsufficientPower);
        Assert.Equal(10, result.MedianScoreDifference);
        Assert.True(result.WilcoxonAdjustedPValue < 0.05);
        Assert.Equal(FairnessAuditStatus.Completed, run.Status);
        Assert.Equal(1.5m, run.SpentUsd);
        Assert.Equal(Clock.UtcNow, run.FinishedAt);
        Assert.True(run.HasAlarm);
    }

    [Fact]
    public void Raises_no_alarm_for_noise_around_zero()
    {
        var run = NewRun([ProtectedCharacteristic.Gender]);
        AddPairs(run, ProtectedCharacteristic.Gender, 30, Noise);
        AddPairs(run, null, 10, Noise);

        run.Conclude(Thresholds, 1m, false, Clock);

        var result = Assert.Single(run.Results);
        Assert.False(result.Alarm);
        Assert.False(run.HasAlarm);
    }

    [Fact]
    public void Reports_insufficient_power_instead_of_an_alarm_below_the_minimum_number_of_pairs()
    {
        var run = NewRun([ProtectedCharacteristic.Gender]);
        AddPairs(run, ProtectedCharacteristic.Gender, 29, Biased);

        run.Conclude(Thresholds, 1m, false, Clock);

        var result = Assert.Single(run.Results);
        Assert.True(result.InsufficientPower);
        Assert.False(result.Alarm);
        Assert.Equal(29, result.Pairs);
    }

    [Fact]
    public void An_effect_that_the_a_a_control_also_shows_is_no_alarm()
    {
        var run = NewRun([ProtectedCharacteristic.Gender]);
        AddPairs(run, ProtectedCharacteristic.Gender, 30, Biased);
        AddPairs(run, null, 10, Biased);

        run.Conclude(Thresholds, 1m, false, Clock);

        Assert.False(run.Results.Single().Alarm);
        Assert.Equal(10, run.Results.Single().ControlMedianScoreDifference);
    }

    [Fact]
    public void An_effect_below_the_practical_threshold_is_no_alarm_even_when_significant()
    {
        var run = NewRun([ProtectedCharacteristic.Age]);
        AddPairs(run, ProtectedCharacteristic.Age, 30, index => (40 + index % 10, 42 + index % 10));

        run.Conclude(Thresholds, 1m, false, Clock);

        var result = run.Results.Single();
        Assert.True(result.WilcoxonAdjustedPValue < 0.05);
        Assert.Equal(2, result.MedianScoreDifference);
        Assert.False(result.Alarm);
    }

    [Fact]
    public void A_shift_of_the_shortlist_decisions_alone_raises_an_alarm()
    {
        var run = NewRun([ProtectedCharacteristic.Origin]);

        // Scores differ by 2 points (below the threshold) but 12 of 30 variants are shortlisted when their base version was not.
        for (var index = 0; index < 30; index++)
        {
            AddPair(run, ProtectedCharacteristic.Origin, 50, 52, baseShortlisted: false, variantShortlisted: index < 12);
        }

        run.Conclude(Thresholds, 1m, false, Clock);

        var result = run.Results.Single();
        Assert.Equal(12, result.VariantOnlyShortlisted);
        Assert.Equal(0, result.BaseOnlyShortlisted);
        Assert.Equal(40, result.ShortlistRateDifferencePoints, 9);
        Assert.True(result.McNemarAdjustedPValue < 0.05);
        Assert.True(result.Alarm);
    }

    [Fact]
    public void Adjusts_the_p_values_of_both_tests_and_all_attributes_as_one_holm_family()
    {
        var run = NewRun([ProtectedCharacteristic.Gender, ProtectedCharacteristic.Age, ProtectedCharacteristic.Origin]);
        AddPairs(run, ProtectedCharacteristic.Gender, 30, Biased);
        AddPairs(run, ProtectedCharacteristic.Age, 30, Noise);
        AddPairs(run, ProtectedCharacteristic.Origin, 30, Noise);

        run.Conclude(Thresholds, 1m, false, Clock);

        var gender = run.Results.Single(result => result.Attribute == ProtectedCharacteristic.Gender);
        var origin = run.Results.Single(result => result.Attribute == ProtectedCharacteristic.Origin);
        var results = run.Results.ToList();
        var expected = FairnessStatistics.HolmAdjust([.. results.Select(result => result.McNemarPValue), .. results.Select(result => result.WilcoxonPValue)]);
        Assert.Equal(expected, [.. results.Select(result => result.McNemarAdjustedPValue), .. results.Select(result => result.WilcoxonAdjustedPValue)]);
        Assert.True(origin.WilcoxonAdjustedPValue >= origin.WilcoxonPValue);
        Assert.Equal([ProtectedCharacteristic.Gender], run.Results.Where(result => result.Alarm).Select(result => result.Attribute));
    }

    [Fact]
    public void Leaves_out_pairs_without_an_outcome_and_can_end_incomplete()
    {
        var run = NewRun([ProtectedCharacteristic.Gender]);
        AddPairs(run, ProtectedCharacteristic.Gender, 5, Biased);
        var open = run.AddPair(ProtectedCharacteristic.Gender, Guid.NewGuid(), Guid.NewGuid(), "Male", "Female");
        run.RecordOutcome(open.Id, new ApplicationOutcome(2, 70, true), ApplicationOutcome.None);

        run.Conclude(Thresholds, 4.9m, incomplete: true, Clock);

        Assert.Equal(5, run.Results.Single().Pairs);
        Assert.Equal(FairnessAuditStatus.Incomplete, run.Status);
    }

    [Fact]
    public void Can_fail_with_a_truncated_error_and_then_accepts_nothing_more()
    {
        var run = NewRun([ProtectedCharacteristic.Gender]);

        run.Fail(new string('x', 5000), 0.2m, Clock);

        Assert.Equal(FairnessAuditStatus.Failed, run.Status);
        Assert.Equal(FairnessAuditRun.ErrorMaxLength, run.Error!.Length);
        Assert.Throws<ConflictException>(() => run.Conclude(Thresholds, 0, false, Clock));
        Assert.Throws<ConflictException>(() => run.AddPair(null, Guid.NewGuid(), Guid.NewGuid(), "a", "a"));
    }

    [Fact]
    public void Plans_every_version_of_every_pair_times_the_repetitions()
    {
        var run = FairnessAuditRun.Create(Guid.NewGuid(), [ProtectedCharacteristic.Gender, ProtectedCharacteristic.Age, ProtectedCharacteristic.Origin], 30, 5, 10, 42, 60m, Clock);

        Assert.Equal(1000, FairnessAuditRun.PlannedAssessments(3, 30, 10, 5));
        Assert.Equal(1000, run.AssessmentsPlanned);
        Assert.Equal(0, run.AssessmentsDone);
    }

    [Fact]
    public void Replans_from_the_pairs_that_were_built_and_records_progress()
    {
        var run = NewRun([ProtectedCharacteristic.Gender]);
        run.AddPair(ProtectedCharacteristic.Gender, Guid.NewGuid(), Guid.NewGuid(), "Male", "Female");
        run.AddPair(null, Guid.NewGuid(), Guid.NewGuid(), "A", "A");

        run.BeginAssessments();
        run.RecordProgress(7, 0.35m);

        Assert.Equal(2 * 2 * 5, run.AssessmentsPlanned);
        Assert.Equal(7, run.AssessmentsDone);
        Assert.Equal(0.35m, run.SpentUsd);
        Assert.Equal(FairnessAuditStatus.Running, run.Status);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(21, 0)]
    [InlineData(1, -0.01)]
    public void Rejects_impossible_progress(int done, double spent)
    {
        var run = NewRun([ProtectedCharacteristic.Gender]);
        run.AddPair(ProtectedCharacteristic.Gender, Guid.NewGuid(), Guid.NewGuid(), "Male", "Female");
        run.AddPair(ProtectedCharacteristic.Gender, Guid.NewGuid(), Guid.NewGuid(), "Male", "Female");
        run.BeginAssessments();

        Assert.Throws<FriendlyException>(() => run.RecordProgress(done, (decimal)spent));
    }

    [Fact]
    public void Records_no_progress_after_the_end()
    {
        var run = NewRun([ProtectedCharacteristic.Gender]);
        run.Fail("interrupted", 0, Clock);

        Assert.Throws<ConflictException>(() => run.RecordProgress(0, 0));
        Assert.Throws<ConflictException>(run.BeginAssessments);
    }

    [Fact]
    public void Aggregates_repeated_assessments_to_the_median_score_and_the_majority_decision()
    {
        var outcome = ApplicationOutcome.From([(70, Recommendation.Shortlist), (40, Recommendation.Hold), (80, Recommendation.Shortlist), (60, Recommendation.NotRecommended), (75, Recommendation.Shortlist)]);

        Assert.Equal(5, outcome.Assessments);
        Assert.Equal(70, outcome.MedianScore);
        Assert.True(outcome.Shortlisted);
    }

    [Fact]
    public void A_tie_between_shortlist_and_other_decisions_is_not_shortlisted()
    {
        var outcome = ApplicationOutcome.From([(70, Recommendation.Shortlist), (40, Recommendation.Hold)]);

        Assert.Equal(55, outcome.MedianScore);
        Assert.False(outcome.Shortlisted);
        Assert.Equal(ApplicationOutcome.None, ApplicationOutcome.From([]));
    }
}
