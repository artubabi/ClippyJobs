namespace ClippyJobs.McpServer.Domain.Fairness;

/// <summary>The page of counterfactual pairs a client asks for: at most <see cref="MaxCount"/>, from a position that is never negative.</summary>
public sealed record PairPage(int From, int Count)
{
    public const int MaxCount = 50;

    public static PairPage Of(int from, int count) => new(Math.Max(0, from), Math.Clamp(count, 0, MaxCount));
}
