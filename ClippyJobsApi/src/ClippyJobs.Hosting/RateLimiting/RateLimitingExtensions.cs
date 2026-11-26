using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.Hosting.RateLimiting;

public static class RateLimitingExtensions
{
    private const string UnknownClient = "unknown";

    public static IServiceCollection AddClientIpTokenBucketPolicies(
        this IServiceCollection services,
        IConfiguration configuration,
        params RateLimitPolicy[] policies)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            foreach (var policy in policies)
            {
                var settings = ReadSettings(configuration, policy);
                options.AddPolicy(policy.Name, context => RateLimitPartition.GetTokenBucketLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? UnknownClient,
                    _ => new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = settings.TokenLimit,
                        TokensPerPeriod = settings.TokensPerPeriod,
                        ReplenishmentPeriod = TimeSpan.FromSeconds(settings.ReplenishmentPeriodSeconds),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    }));
            }
        });

        return services;
    }

    private static TokenBucketSettings ReadSettings(IConfiguration configuration, RateLimitPolicy policy)
    {
        var settings = new TokenBucketSettings
        {
            TokenLimit = policy.TokenLimit,
            TokensPerPeriod = policy.TokensPerPeriod,
            ReplenishmentPeriodSeconds = policy.ReplenishmentPeriodSeconds,
        };
        configuration.GetSection($"RateLimiting:{policy.Name}").Bind(settings);
        return settings;
    }
}
