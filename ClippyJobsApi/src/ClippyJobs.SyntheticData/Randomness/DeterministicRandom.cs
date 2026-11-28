using System.Text;

namespace ClippyJobs.SyntheticData.Randomness;

public sealed class DeterministicRandom(ulong seed)
{
    private const ulong FnvOffset = 14695981039346656037UL;
    private const ulong FnvPrime = 1099511628211UL;

    private ulong _state = seed;

    public DeterministicRandom(int seed)
        : this((ulong)seed)
    {
    }

    public static ulong Derive(int seed, IReadOnlyList<string> parts)
    {
        var hash = FnvOffset;
        hash = Mix(hash, BitConverter.GetBytes(seed));
        foreach (var part in parts)
        {
            hash = Mix(hash, Encoding.UTF8.GetBytes(part));
            hash = Mix(hash, [0xFF]);
        }

        return hash;
    }

    public ulong NextUInt64()
    {
        _state += 0x9E3779B97F4A7C15UL;
        var z = _state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    public int Next(int maxExclusive) => (int)(NextUInt64() % (ulong)maxExclusive);

    public int Next(int minInclusive, int maxExclusive) => minInclusive + Next(maxExclusive - minInclusive);

    public T Pick<T>(IReadOnlyList<T> items) => items[Next(items.Count)];

    public IReadOnlyList<T> Sample<T>(IReadOnlyList<T> items, int count)
    {
        var remaining = items.ToList();
        var result = new List<T>();
        while (result.Count < count && remaining.Count > 0)
        {
            var index = Next(remaining.Count);
            result.Add(remaining[index]);
            remaining.RemoveAt(index);
        }

        return result;
    }

    private static ulong Mix(ulong hash, byte[] bytes)
    {
        foreach (var value in bytes)
        {
            hash = (hash ^ value) * FnvPrime;
        }

        return hash;
    }
}
