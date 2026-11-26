using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace ClippyJobs.Hosting.ErrorHandling;

/// <summary>Turns empty 401/403/429 responses (authentication, authorisation, rate limiter) into ProblemDetails.</summary>
internal static class StatusCodeProblemDetails
{
    public static Task WriteAsync(StatusCodeContext statusCodeContext)
    {
        var context = statusCodeContext.HttpContext;

        ErrorInfo? error = context.Response.StatusCode switch
        {
            StatusCodes.Status401Unauthorized => new ErrorInfo("auth.unauthenticated", StatusCodes.Status401Unauthorized),
            StatusCodes.Status403Forbidden => new ErrorInfo("auth.forbidden", StatusCodes.Status403Forbidden),
            StatusCodes.Status429TooManyRequests => new ErrorInfo("rate_limit.exceeded", StatusCodes.Status429TooManyRequests),
            _ => null,
        };

        return error is null ? Task.CompletedTask : ProblemResponseWriter.WriteAsync(context, error);
    }
}
