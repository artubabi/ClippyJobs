using System.Net.Mime;
using ClippyJobs.Common.Correlation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace ClippyJobs.Common.ErrorHandling;

internal static class ProblemResponseWriter
{
    public static Task WriteAsync(HttpContext context, ErrorInfo error)
    {
        var problem = new ProblemDetails
        {
            Status = error.StatusCode,
            Title = ReasonPhrase(error.StatusCode),
        };
        problem.Extensions["code"] = error.Code;
        problem.Extensions["correlationId"] = context.Items[CorrelationIdMiddleware.ItemKey] as string;
        if (error.Errors is { Count: > 0 })
        {
            problem.Extensions["errors"] = error.Errors;
        }

        context.Response.StatusCode = error.StatusCode;
        return context.Response.WriteAsJsonAsync(problem, options: null, contentType: MediaTypeNames.Application.ProblemJson);
    }

    private static string ReasonPhrase(int statusCode) =>
        Microsoft.AspNetCore.WebUtilities.ReasonPhrases.GetReasonPhrase(statusCode);
}
