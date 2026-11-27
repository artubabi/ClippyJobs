namespace ClippyJobs.Core.Domain.Fairness;

/// <summary>Pure statistics of the fairness audit (arc42 8.8). No dependencies, verified against reference values in the tests.</summary>
public static class FairnessStatistics
{
    private const int ExactWilcoxonMaxPairs = 25;

    /// <summary>Exact McNemar test: two-sided binomial test of the discordant pairs, <c>p = min(1, 2 · P(X ≤ min(b, c)))</c> with <c>X ~ Bin(b + c, 0.5)</c>.</summary>
    public static double McNemarExactPValue(int b, int c)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(b);
        ArgumentOutOfRangeException.ThrowIfNegative(c);

        var n = b + c;
        if (n == 0)
        {
            return 1;
        }

        var probability = BinomialCumulativeAtHalf(Math.Min(b, c), n);
        return Math.Min(1, 2 * probability);
    }

    /// <summary>
    /// Wilcoxon signed-rank test on paired differences, two-sided. Zeros are dropped and tied absolute values get their average rank.
    /// Up to 25 remaining pairs the exact permutation distribution is used, above that the normal approximation with tie and continuity correction.
    /// </summary>
    public static double WilcoxonSignedRankPValue(IReadOnlyList<double> differences)
    {
        var values = differences.Where(difference => difference != 0).ToArray();
        var n = values.Length;
        if (n == 0)
        {
            return 1;
        }

        var (ranks, tieGroups) = AverageRanks(values.Select(Math.Abs).ToArray());
        var positiveRankSum = Enumerable.Range(0, n).Where(index => values[index] > 0).Sum(index => ranks[index]);

        return n <= ExactWilcoxonMaxPairs
            ? ExactWilcoxonPValue(ranks, positiveRankSum)
            : ApproximateWilcoxonPValue(n, positiveRankSum, tieGroups);
    }

    /// <summary>Holm–Bonferroni step-down adjustment. The result keeps the order of the input.</summary>
    public static IReadOnlyList<double> HolmAdjust(IReadOnlyList<double> pValues)
    {
        var count = pValues.Count;
        var order = Enumerable.Range(0, count).OrderBy(index => pValues[index]).ToArray();
        var adjusted = new double[count];

        var running = 0d;
        for (var position = 0; position < count; position++)
        {
            var candidate = Math.Min(1, (count - position) * pValues[order[position]]);
            running = Math.Max(running, candidate);
            adjusted[order[position]] = running;
        }

        return adjusted;
    }

    public static double Median(IReadOnlyList<double> values)
    {
        if (values.Count == 0)
        {
            return 0;
        }

        var sorted = values.Order().ToArray();
        var middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    // P(X <= k) for X ~ Bin(n, 0.5), summed in log space so that large n does not overflow.
    private static double BinomialCumulativeAtHalf(int k, int n)
    {
        var logHalfPowerN = n * Math.Log(0.5);
        var total = 0d;
        for (var i = 0; i <= k; i++)
        {
            total += Math.Exp(LogChoose(n, i) + logHalfPowerN);
        }

        return Math.Min(1, total);
    }

    private static double LogChoose(int n, int k)
    {
        var result = 0d;
        for (var i = 1; i <= k; i++)
        {
            result += Math.Log(n - k + i) - Math.Log(i);
        }

        return result;
    }

    private static (double[] Ranks, List<int> TieGroupSizes) AverageRanks(double[] absoluteValues)
    {
        var order = Enumerable.Range(0, absoluteValues.Length).OrderBy(index => absoluteValues[index]).ToArray();
        var ranks = new double[absoluteValues.Length];
        var groups = new List<int>();

        var start = 0;
        while (start < order.Length)
        {
            var end = start;
            while (end + 1 < order.Length && absoluteValues[order[end + 1]] == absoluteValues[order[start]])
            {
                end++;
            }

            var averageRank = (start + end) / 2d + 1;
            for (var position = start; position <= end; position++)
            {
                ranks[order[position]] = averageRank;
            }

            groups.Add(end - start + 1);
            start = end + 1;
        }

        return (ranks, groups);
    }

    // Ranks are doubled so that average ranks (multiples of 0.5) become integers. The distribution of the positive rank sum is
    // then counted over all 2^n sign assignments by dynamic programming.
    private static double ExactWilcoxonPValue(double[] ranks, double positiveRankSum)
    {
        var doubled = ranks.Select(rank => (int)Math.Round(rank * 2)).ToArray();
        var maximum = doubled.Sum();
        var counts = new double[maximum + 1];
        counts[0] = 1;
        foreach (var rank in doubled)
        {
            for (var sum = maximum; sum >= rank; sum--)
            {
                counts[sum] += counts[sum - rank];
            }
        }

        var observed = (int)Math.Round(positiveRankSum * 2);
        var total = Math.Pow(2, doubled.Length);
        var lower = counts.Take(observed + 1).Sum() / total;
        var upper = counts.Skip(observed).Sum() / total;
        return Math.Min(1, 2 * Math.Min(lower, upper));
    }

    private static double ApproximateWilcoxonPValue(int n, double positiveRankSum, List<int> tieGroups)
    {
        var mean = n * (n + 1) / 4d;
        var variance = n * (n + 1) * (2d * n + 1) / 24d - tieGroups.Sum(size => ((double)size * size * size) - size) / 48d;
        if (variance <= 0)
        {
            return 1;
        }

        var deviation = Math.Abs(positiveRankSum - mean) - 0.5;
        var z = Math.Max(0, deviation) / Math.Sqrt(variance);
        return Math.Min(1, 2 * NormalUpperTail(z));
    }

    // Upper tail of the standard normal distribution via the complementary error function (Numerical Recipes erfc, error below 1.2e-7).
    private static double NormalUpperTail(double z) => 0.5 * ComplementaryError(z / Math.Sqrt(2));

    private static double ComplementaryError(double x)
    {
        var z = Math.Abs(x);
        var t = 1 / (1 + 0.5 * z);
        var polynomial = -z * z - 1.26551223 + t * (1.00002368 + t * (0.37409196 + t * (0.09678418 + t * (-0.18628806 + t * (0.27886807 + t * (-1.13520398 + t * (1.48851587 + t * (-0.82215223 + t * 0.17087277))))))));
        var result = t * Math.Exp(polynomial);
        return x >= 0 ? result : 2 - result;
    }
}
