using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Hosting.ErrorHandling;

/// <summary>
/// Converts every exception into a ProblemDetails response (arc42 8.7). Never exposes exception messages or stack traces.
/// </summary>
internal sealed partial class ErrorHandlingMiddleware(
    RequestDelegate next,
    IOptions<ErrorMappingOptions> options,
    ILogger<ErrorHandlingMiddleware> logger)
{
    public const string ValidationFailedCode = "validation_failed";
    public const string UnexpectedErrorCode = "unexpected_error";

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception exception) when (!context.Response.HasStarted && !IsClientAbort(context, exception))
        {
            await HandleAsync(context, exception);
        }
    }

    private static bool IsClientAbort(HttpContext context, Exception exception) =>
        exception is OperationCanceledException && context.RequestAborted.IsCancellationRequested;

    private async Task HandleAsync(HttpContext context, Exception exception)
    {
        var mapped = options.Value.Resolve(exception);
        if (mapped is not null)
        {
            LogExpectedError(mapped.Code, mapped.StatusCode);
            await ProblemResponseWriter.WriteAsync(context, mapped);
        }
        else if (exception is BadHttpRequestException)
        {
            LogExpectedError(ValidationFailedCode, StatusCodes.Status400BadRequest);
            await ProblemResponseWriter.WriteAsync(context, new ErrorInfo(ValidationFailedCode, StatusCodes.Status400BadRequest));
        }
        else
        {
            LogUnexpectedError(exception);
            await ProblemResponseWriter.WriteAsync(context, new ErrorInfo(UnexpectedErrorCode, StatusCodes.Status500InternalServerError));
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Request failed with expected error {ErrorCode} ({StatusCode})")]
    private partial void LogExpectedError(string errorCode, int statusCode);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception while processing the request")]
    private partial void LogUnexpectedError(Exception exception);
}
