using Microsoft.AspNetCore.Http;
using Serilog.Context;

namespace ClippyJobs.Hosting.Correlation;

/// <summary>
/// Reads <c>X-Correlation-Id</c> (or generates one), exposes it to the request, the log context and the response.
/// </summary>
internal sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-Id";
    public const string ItemKey = "ClippyJobs.CorrelationId";
    public const string LogPropertyName = "CorrelationId";

    private const int MaxLength = 64;

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = ReadIncoming(context) ?? Guid.NewGuid().ToString("N");

        context.Items[ItemKey] = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty(LogPropertyName, correlationId))
        {
            await next(context);
        }
    }

    // The value ends up in logs and headers: accept only a short, harmless token.
    private static string? ReadIncoming(HttpContext context)
    {
        var value = context.Request.Headers[HeaderName].ToString();

        return value.Length is > 0 and <= MaxLength && value.All(IsAllowed) ? value : null;
    }

    private static bool IsAllowed(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.';
}
