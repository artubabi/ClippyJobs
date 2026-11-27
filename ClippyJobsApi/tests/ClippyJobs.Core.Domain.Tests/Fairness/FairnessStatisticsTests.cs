using ClippyJobs.Core.Domain.Fairness;

namespace ClippyJobs.Core.Domain.Tests.Fairness;

/// <summary>Reference values computed with SciPy 1.11 (binomtest, wilcoxon) and, for tied data, by enumerating all sign assignments.</summary>
public class FairnessStatisticsTests
{
    private const double Tolerance = 1e-9;

    [Theory]
    [InlineData(3, 9, 0.14599609375)]
    [InlineData(1, 7, 0.0703125)]
    [InlineData(7, 1, 0.0703125)]
    [InlineData(0, 6, 0.03125)]
    [InlineData(2, 13, 0.00738525390625)]
    [InlineData(15, 4, 0.0192108154296875)]
    [InlineData(10, 10, 1.0)]
    [InlineData(0, 0, 1.0)]
    public void McNemar_exact_matches_the_binomial_reference(int b, int c, double expected) =>
        Assert.Equal(expected, FairnessStatistics.McNemarExactPValue(b, c), Tolerance);

    [Fact]
    public void McNemar_rejects_negative_counts() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => FairnessStatistics.McNemarExactPValue(-1, 3));

    [Fact]
    public void Wilcoxon_exact_matches_the_textbook_example()
    {
        // Differences of the nine paired observations of the classic Wilcoxon (1945) data set: W = 5, p = 0.0390625.
        double[] differences = [0.952, -0.147, 1.022, 0.43, 0.62, 0.59, 0.49, -0.08, 0.01];

        Assert.Equal(0.0390625, FairnessStatistics.WilcoxonSignedRankPValue(differences), Tolerance);
    }

    [Fact]
    public void Wilcoxon_exact_drops_zeros_and_averages_tied_ranks()
    {
        double[] differences = [5, -3, 3, 0, 2, -2, 4, 4, -1, 6, 0, -4];

        Assert.Equal(0.232421875, FairnessStatistics.WilcoxonSignedRankPValue(differences), Tolerance);
    }

    [Fact]
    public void Wilcoxon_exact_for_only_positive_differences_is_two_to_the_minus_n_plus_one() =>
        Assert.Equal(0.0078125, FairnessStatistics.WilcoxonSignedRankPValue([10, 10, 10, 10, 10, 10, 10, 10]), Tolerance);

    [Fact]
    public void Wilcoxon_is_exact_up_to_25_pairs_with_ties()
    {
        double[] differences = [45, -47, 52, 12, -33, -48, -22, 12, 29, 5, 13, 51, 40, 51, -50, -52, -19, -28, 37, 17, -55, 1, 50, 39, -15];

        Assert.Equal(0.7061816453933716, FairnessStatistics.WilcoxonSignedRankPValue(differences), Tolerance);
    }

    [Fact]
    public void Wilcoxon_normal_approximation_uses_tie_and_continuity_correction()
    {
        double[] differences = [0, 1, 6, 10, -9, -6, 8, 10, -4, -3, 9, -1, -4, 8, -4, -1, 4, 2, -8, -9, 9, 6, 8, 2, 8, -3, 0, 7, -7, -3, -7, 0, 11, -7, -1, -1, 9, -5, 1, -4];

        Assert.Equal(0.3932308165731013, FairnessStatistics.WilcoxonSignedRankPValue(differences), 1e-7);
    }

    [Fact]
    public void Wilcoxon_normal_approximation_matches_the_reference_for_real_valued_differences()
    {
        double[] differences =
        [
            1.5, 0.7, 5.4, 4.5, -6.6, -4.2, 1.0, 0.2, 2.1, 2.2, 7.9, -1.8, 0.4, 7.6, 3.4, 3.5, 0.0, -3.4, 2.0, 1.8,
            -2.2, -0.5, 1.3, -1.3, 1.2, 1.8, 1.6, 0.0, 3.3, 4.2,
        ];

        Assert.Equal(0.02961251224066393, FairnessStatistics.WilcoxonSignedRankPValue(differences), 1e-7);
    }

    [Fact]
    public void Wilcoxon_normal_approximation_handles_one_dominant_sign()
    {
        double[] differences = [.. Enumerable.Repeat(10d, 28), -10, -10];

        Assert.Equal(2.1889330650537945e-06, FairnessStatistics.WilcoxonSignedRankPValue(differences), 1e-10);
    }

    [Fact]
    public void Wilcoxon_without_non_zero_differences_gives_one()
    {
        Assert.Equal(1.0, FairnessStatistics.WilcoxonSignedRankPValue([]), Tolerance);
        Assert.Equal(1.0, FairnessStatistics.WilcoxonSignedRankPValue([0, 0, 0]), Tolerance);
    }

    [Fact]
    public void Holm_matches_the_reference_of_p_adjust()
    {
        // R: p.adjust(c(0.01, 0.04, 0.03), "holm") = 0.03 0.06 0.06
        var adjusted = FairnessStatistics.HolmAdjust([0.01, 0.04, 0.03]);

        Assert.Equal([0.03, 0.06, 0.06], adjusted.Select(value => Math.Round(value, 12)));
    }

    [Fact]
    public void Holm_keeps_the_order_enforces_monotonicity_and_caps_at_one()
    {
        // R: p.adjust(c(0.5, 0.001, 0.2, 0.04), "holm") = 0.5 0.004 0.4 0.12
        var adjusted = FairnessStatistics.HolmAdjust([0.5, 0.001, 0.2, 0.04]);

        Assert.Equal([0.5, 0.004, 0.4, 0.12], adjusted.Select(value => Math.Round(value, 12)));
        Assert.Equal([1.0, 1.0], FairnessStatistics.HolmAdjust([0.6, 0.7]));
        Assert.Empty(FairnessStatistics.HolmAdjust([]));
    }

    [Theory]
    [InlineData(new double[] { 3, 1, 2 }, 2.0)]
    [InlineData(new double[] { 4, 1, 3, 2 }, 2.5)]
    [InlineData(new double[] { -5 }, -5.0)]
    [InlineData(new double[] { }, 0.0)]
    public void Median_averages_the_middle_values(double[] values, double expected) =>
        Assert.Equal(expected, FairnessStatistics.Median(values), Tolerance);
}
