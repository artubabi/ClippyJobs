using System.Security.Cryptography;
using System.Text;
using ClippyJobs.Common.TokenExchange;

namespace ClippyJobs.McpServer.Infrastructure.Security;

/// <summary>
/// The exchanged tokens in memory, per subject token, until shortly before they expire. Requests that arrive together share one exchange,
/// a failed exchange is not kept, and the number of entries is bounded. The key is a hash, so the subject token itself is not stored.
/// </summary>
public sealed class ExchangedTokenCache(TimeProvider clock)
{
    public const int MaxEntries = 500;

    public static readonly TimeSpan ExpiryMargin = TimeSpan.FromSeconds(30);

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Task<ExchangedToken>> _entries = new(StringComparer.Ordinal);

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count;
            }
        }
    }

    public Task<ExchangedToken> GetAsync(string subjectToken, Func<Task<ExchangedToken>> exchange)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(subjectToken)));
        lock (_gate)
        {
            if (_entries.TryGetValue(key, out var known) && IsUsable(known))
            {
                return known;
            }

            _entries.Remove(key);
            MakeRoom();
            // On the thread pool, so no part of the exchange runs inside the lock
            return _entries[key] = Task.Run(exchange);
        }
    }

    private bool IsUsable(Task<ExchangedToken> entry) =>
        !entry.IsCompleted || (entry.IsCompletedSuccessfully && entry.Result.ExpiresAt - ExpiryMargin > clock.GetUtcNow());

    private void MakeRoom()
    {
        if (_entries.Count < MaxEntries)
        {
            return;
        }

        foreach (var stale in _entries.Where(entry => !IsUsable(entry.Value)).Select(entry => entry.Key).ToList())
        {
            _entries.Remove(stale);
        }

        if (_entries.Count >= MaxEntries)
        {
            // Requests that wait for a running exchange keep their task, so any entry may go; the one that expires first is worth least
            _entries.Remove(_entries.MinBy(entry => entry.Value.IsCompletedSuccessfully ? entry.Value.Result.ExpiresAt : DateTimeOffset.MaxValue).Key);
        }
    }
}
