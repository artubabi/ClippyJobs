using System.Globalization;
using System.Net.Http.Headers;
using System.Threading.RateLimiting;
using ClippyJobs.Api.Authentication;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Common.RateLimiting;
using ClippyJobs.Core.Application.Assistant;
using Microsoft.Net.Http.Headers;

namespace ClippyJobs.Api.Endpoints;

public static class AssistantEndpoints
{
    public const string RateLimitPolicy = "Assistant";
    public const string RateLimitExceededCode = "rate_limit.exceeded";

    /// <summary>Defaults of the <c>Assistant</c> bucket per recruiter (arc42 8.4.4).</summary>
    public static readonly RateLimitPolicy DefaultRateLimit = new(RateLimitPolicy, 5, 1, 120);

    public static IServiceCollection AddAssistantRateLimit(this IServiceCollection services, IConfiguration configuration) =>
        services.AddSingleton(new AssistantRateLimiter(RateLimitingExtensions.CreateKeyedTokenBucket(configuration, DefaultRateLimit)));

    public static IEndpointRouteBuilder MapAssistant(this IEndpointRouteBuilder app)
    {
        app.MapRecruiterGroup("/assistant")
            .MapPost("/chat", async (AssistantChatRequest request, HttpContext context, AssistantService service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.AskAsync(request, BearerToken(context), cancellationToken)))
            .AddEndpointFilter(LimitPerRecruiterAsync);

        return app;
    }

    /// <summary>The Recruiter policy has validated this token; it is exchanged for a token of the MCP server and goes to the identity provider only.</summary>
    private static string BearerToken(HttpContext context) =>
        AuthenticationHeaderValue.TryParse(context.Request.Headers.Authorization, out var header) && header.Parameter is { Length: > 0 } token
            ? token
            : throw new FriendlyException("auth.unauthenticated", StatusCodes.Status401Unauthorized);

    /// <summary>Runs after authorisation, so the bucket belongs to the validated <c>sub</c> and an anonymous caller uses none.</summary>
    private static async ValueTask<object?> LimitPerRecruiterAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        var context = invocation.HttpContext;
        var limiter = context.RequestServices.GetRequiredService<AssistantRateLimiter>();
        var subject = context.User.FindFirst(AuthenticationSetup.SubjectClaimType)?.Value ?? "unidentified";
        using var lease = await limiter.Buckets.AcquireAsync($"sub:{subject}", 1, context.RequestAborted);
        if (!lease.IsAcquired)
        {
            if (lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            {
                context.Response.Headers[HeaderNames.RetryAfter] = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            }

            throw new FriendlyException(RateLimitExceededCode, StatusCodes.Status429TooManyRequests);
        }

        return await next(invocation);
    }
}

public sealed class AssistantRateLimiter(PartitionedRateLimiter<string> buckets) : IDisposable
{
    public PartitionedRateLimiter<string> Buckets { get; } = buckets;

    public void Dispose() => Buckets.Dispose();
}
