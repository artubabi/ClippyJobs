using ClippyJobs.Common.RateLimiting;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ClippyJobs.IdentityProvider.Api.Endpoints;

/// <summary>
/// The limits of the sign-in and of the token endpoint per client IP (arc42 8.4.4). The strict ones slow down guessing passwords and client
/// secrets. Token exchange has buckets of its own, because one service exchanges for all of its users from one address.
/// </summary>
public static class TokenRateLimits
{
    public static readonly RateLimitPolicy Standard = new(TokenEndpoints.RateLimitPolicy, 10, 1, 30);
    public static readonly RateLimitPolicy SignIn = new("SignIn", 10, 1, 30);
    public static readonly RateLimitPolicy Exchange = new("TokenExchange", 60, 1, 1);

    /// <summary>Only a small form is read before the limiter; anything else counts against the strict limit unread.</summary>
    private const int MaxFormBytes = 16 * 1024;

    private const string ExchangeItemKey = "ClippyJobs.IdentityProvider.IsTokenExchange";

    public static IServiceCollection AddTokenRateLimits(this IServiceCollection services, IConfiguration configuration) =>
        services
            .AddClientIpTokenBucketPolicies(configuration, [SignIn])
            .AddClientIpTokenBucketPolicy(configuration, Standard, Exchange, context => context.Items.ContainsKey(ExchangeItemKey));

    /// <summary>Marks token exchange requests for the rate limiter, which cannot read the form itself. OpenIddict reads the same, already parsed form later.</summary>
    public static IApplicationBuilder UseTokenGrantDetection(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        if (await IsTokenExchangeAsync(context))
        {
            context.Items[ExchangeItemKey] = true;
        }

        await next(context);
    });

    private static async Task<bool> IsTokenExchangeAsync(HttpContext context)
    {
        var request = context.Request;
        if (!HttpMethods.IsPost(request.Method)
            || request.Path != OpenIddictSetup.TokenEndpointPath
            || request.ContentLength is not (> 0 and <= MaxFormBytes)
            || request.ContentType?.StartsWith("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase) != true)
        {
            return false;
        }

        try
        {
            var form = await request.ReadFormAsync(context.RequestAborted);
            return form["grant_type"] is [GrantTypes.TokenExchange];
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }
}
