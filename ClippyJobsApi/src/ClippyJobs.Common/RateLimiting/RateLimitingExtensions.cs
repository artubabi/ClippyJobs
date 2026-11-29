using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.Common.RateLimiting;

public static class RateLimitingExtensions
{
    public static IServiceCollection AddClientIpTokenBucketPolicies(
        this IServiceCollection services,
        IConfiguration configuration,
        IReadOnlyList<RateLimitPolicy> policies) =>
        services.AddTokenBucketPolicies(configuration, context => ClientIpPartition.KeyFor(context.Connection.RemoteIpAddress), policies);

    public static IServiceCollection AddRouteValueTokenBucketPolicies(
        this IServiceCollection services,
        IConfiguration configuration,
        string routeValueName,
        IReadOnlyList<RateLimitPolicy> policies) =>
        services.AddTokenBucketPolicies(
            configuration,
            context => RouteGuidPartition.KeyFor(context.Request.RouteValues[routeValueName], context.Connection.RemoteIpAddress),
            policies);

    /// <summary>One bucket shared by every request that <paramref name="applies"/> to, as a ceiling above the per-caller policies.</summary>
    public static IServiceCollection AddGlobalTokenBucket(
        this IServiceCollection services,
        IConfiguration configuration,
        RateLimitPolicy policy,
        Func<HttpContext, bool> applies)
    {
        var settings = ReadSettings(configuration, policy);
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context => applies(context)
                ? RateLimitPartition.GetTokenBucketLimiter(policy.Name, _ => BucketOptions(settings))
                : RateLimitPartition.GetNoLimiter(string.Empty));
        });

        return services;
    }

    public static IServiceCollection AddTokenBucketPolicies(
        this IServiceCollection services,
        IConfiguration configuration,
        Func<HttpContext, string> partitionKey,
        IReadOnlyList<RateLimitPolicy> policies)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            foreach (var policy in policies)
            {
                var settings = ReadSettings(configuration, policy);
                options.AddPolicy(policy.Name, context => RateLimitPartition.GetTokenBucketLimiter(partitionKey(context), _ => BucketOptions(settings)));
            }
        });

        return services;
    }

    /// <summary>
    /// A token bucket per key for a limit that needs the authenticated caller, which the rate limiter middleware
    /// (it runs before authentication) does not know. The host acquires a lease itself, e.g. in an endpoint filter.
    /// </summary>
    public static PartitionedRateLimiter<string> CreateKeyedTokenBucket(IConfiguration configuration, RateLimitPolicy policy)
    {
        var settings = ReadSettings(configuration, policy);
        return PartitionedRateLimiter.Create<string, string>(key => RateLimitPartition.GetTokenBucketLimiter(key, _ => BucketOptions(settings)));
    }

    private static TokenBucketRateLimiterOptions BucketOptions(TokenBucketSettings settings) => new()
    {
        TokenLimit = settings.TokenLimit,
        TokensPerPeriod = settings.TokensPerPeriod,
        ReplenishmentPeriod = TimeSpan.FromSeconds(settings.ReplenishmentPeriodSeconds),
        QueueLimit = 0,
        AutoReplenishment = true,
    };

    private static TokenBucketSettings ReadSettings(IConfiguration configuration, RateLimitPolicy policy)
    {
        var settings = new TokenBucketSettings
        {
            TokenLimit = policy.TokenLimit,
            TokensPerPeriod = policy.TokensPerPeriod,
            ReplenishmentPeriodSeconds = policy.ReplenishmentPeriodSeconds,
        };
        configuration.GetSection($"RateLimiting:{policy.Name}").Bind(settings);
        RequireAtLeastOne(policy, nameof(settings.TokenLimit), settings.TokenLimit);
        RequireAtLeastOne(policy, nameof(settings.TokensPerPeriod), settings.TokensPerPeriod);
        RequireAtLeastOne(policy, nameof(settings.ReplenishmentPeriodSeconds), settings.ReplenishmentPeriodSeconds);
        return settings;
    }

    private static void RequireAtLeastOne(RateLimitPolicy policy, string key, int value)
    {
        if (value < 1)
        {
            throw new InvalidOperationException($"RateLimiting:{policy.Name}:{key} must be at least 1, but is {value}.");
        }
    }
}
