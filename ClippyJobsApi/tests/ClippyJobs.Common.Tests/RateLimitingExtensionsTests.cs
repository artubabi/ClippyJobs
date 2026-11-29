using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ClippyJobs.Common.RateLimiting;

namespace ClippyJobs.Common.Tests;

public class RateLimitingExtensionsTests
{
    private static readonly RateLimitPolicy Policy = new("Public", 5, 1, 720);

    [Fact]
    public void The_defaults_of_the_policy_are_valid_without_configuration()
    {
        var exception = Record.Exception(() => Resolve([]));

        Assert.Null(exception);
    }

    [Theory]
    [InlineData("TokenLimit", "0")]
    [InlineData("TokenLimit", "-1")]
    [InlineData("TokensPerPeriod", "0")]
    [InlineData("TokensPerPeriod", "-3")]
    [InlineData("ReplenishmentPeriodSeconds", "0")]
    [InlineData("ReplenishmentPeriodSeconds", "-10")]
    public void A_value_below_one_fails_and_names_the_policy_and_the_key(string key, string value)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => Resolve(new() { [$"RateLimiting:Public:{key}"] = value }));

        Assert.Contains("RateLimiting:Public:" + key, exception.Message);
    }

    [Fact]
    public void A_value_of_one_is_accepted()
    {
        var exception = Record.Exception(() => Resolve(new()
        {
            ["RateLimiting:Public:TokenLimit"] = "1",
            ["RateLimiting:Public:TokensPerPeriod"] = "1",
            ["RateLimiting:Public:ReplenishmentPeriodSeconds"] = "1",
        }));

        Assert.Null(exception);
    }

    [Fact]
    public void A_keyed_bucket_limits_each_key_on_its_own_and_validates_its_settings()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RateLimiting:Public:TokenLimit"] = "2",
        }).Build();
        using var limiter = RateLimitingExtensions.CreateKeyedTokenBucket(configuration, Policy);

        var first = Enumerable.Range(0, 3).Select(_ => limiter.AttemptAcquire("sub:a").IsAcquired).ToList();
        var other = limiter.AttemptAcquire("sub:b").IsAcquired;

        Assert.Equal([true, true, false], first);
        Assert.True(other);
        var invalid = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["RateLimiting:Public:TokenLimit"] = "0" }).Build();
        Assert.Throws<InvalidOperationException>(() => RateLimitingExtensions.CreateKeyedTokenBucket(invalid, Policy));
    }

    private static RateLimiterOptions Resolve(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddClientIpTokenBucketPolicies(configuration, [Policy]);
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<RateLimiterOptions>>().Value;
    }
}
