using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace ClippyJobs.Hosting.ErrorHandling;

internal static class StatusCodeProblemDetails
{
    private static readonly Dictionary<int, ErrorInfo> Errors = new()
    {
        [StatusCodes.Status401Unauthorized] = new("auth.unauthenticated", StatusCodes.Status401Unauthorized),
        [StatusCodes.Status403Forbidden] = new("auth.forbidden", StatusCodes.Status403Forbidden),
        [StatusCodes.Status429TooManyRequests] = new("rate_limit.exceeded", StatusCodes.Status429TooManyRequests),
    };

    public static Task WriteAsync(StatusCodeContext statusCodeContext)
    {
        var context = statusCodeContext.HttpContext;

        return Errors.TryGetValue(context.Response.StatusCode, out var error)
            ? ProblemResponseWriter.WriteAsync(context, error)
            : Task.CompletedTask;
    }
}
