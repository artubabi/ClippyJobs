using ClippyJobs.Common.TokenExchange;
using ClippyJobs.McpServer.Infrastructure.Security;

namespace ClippyJobs.McpServer.Infrastructure.Tests;

/// <summary>The cache of exchanged tokens (arc42 5.7): one exchange per subject token until shortly before the token expires.</summary>
public class ExchangedTokenCacheTests
{
    private readonly ManualClock _clock = new();
    private readonly ExchangedTokenCache _cache;
    private int _exchanges;

    public ExchangedTokenCacheTests() => _cache = new ExchangedTokenCache(_clock);

    private Task<ExchangedToken> ExchangeAsync() =>
        Task.FromResult(new ExchangedToken($"token-{Interlocked.Increment(ref _exchanges)}", _clock.GetUtcNow().AddMinutes(2)));

    [Fact]
    public async Task A_repeated_call_gets_the_same_token_and_another_subject_gets_its_own()
    {
        var first = await _cache.GetAsync("alice", ExchangeAsync);
        var again = await _cache.GetAsync("alice", ExchangeAsync);
        var other = await _cache.GetAsync("bob", ExchangeAsync);

        Assert.Equal(first, again);
        Assert.NotEqual(first.AccessToken, other.AccessToken);
        Assert.Equal(2, _exchanges);
    }

    [Theory]
    [InlineData(89, 1)]
    [InlineData(90, 2)]
    public async Task A_token_is_used_until_thirty_seconds_before_it_expires(int secondsLater, int exchanges)
    {
        await _cache.GetAsync("alice", ExchangeAsync);
        _clock.Now += TimeSpan.FromSeconds(secondsLater);

        await _cache.GetAsync("alice", ExchangeAsync);

        Assert.Equal(exchanges, _exchanges);
        Assert.Equal(1, _cache.Count);
    }

    [Fact]
    public async Task A_failed_exchange_is_not_kept()
    {
        await Assert.ThrowsAsync<TokenExchangeException>(() => _cache.GetAsync("alice", () => throw new TokenExchangeException(subjectRefused: false)));

        var token = await _cache.GetAsync("alice", ExchangeAsync);

        Assert.Equal("token-1", token.AccessToken);
    }

    [Fact]
    public async Task Calls_that_arrive_together_make_one_exchange()
    {
        var answer = new TaskCompletionSource<ExchangedToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<ExchangedToken> SlowAsync()
        {
            Interlocked.Increment(ref _exchanges);
            return answer.Task;
        }

        var calls = Enumerable.Range(0, 20).Select(_ => _cache.GetAsync("alice", SlowAsync)).ToList();
        answer.SetResult(new ExchangedToken("shared", _clock.GetUtcNow().AddMinutes(2)));
        var tokens = await Task.WhenAll(calls);

        Assert.All(tokens, token => Assert.Equal("shared", token.AccessToken));
        Assert.Equal(1, _exchanges);
    }

    [Fact]
    public async Task The_number_of_entries_is_bounded_and_the_first_to_expire_goes()
    {
        await _cache.GetAsync("oldest", ExchangeAsync);
        _clock.Now += TimeSpan.FromSeconds(1);
        for (var index = 0; index < ExchangedTokenCache.MaxEntries; index++)
        {
            await _cache.GetAsync($"subject-{index}", ExchangeAsync);
        }

        Assert.Equal(ExchangedTokenCache.MaxEntries, _cache.Count);
        var before = _exchanges;
        await _cache.GetAsync($"subject-{ExchangedTokenCache.MaxEntries - 1}", ExchangeAsync);
        Assert.Equal(before, _exchanges);
        await _cache.GetAsync("oldest", ExchangeAsync);
        Assert.Equal(before + 1, _exchanges);
    }

    [Fact]
    public async Task Expired_entries_make_room_first()
    {
        for (var index = 0; index < ExchangedTokenCache.MaxEntries; index++)
        {
            await _cache.GetAsync($"subject-{index}", ExchangeAsync);
        }

        _clock.Now += TimeSpan.FromMinutes(5);
        await _cache.GetAsync("new", ExchangeAsync);

        Assert.Equal(1, _cache.Count);
    }

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
