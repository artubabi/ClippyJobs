using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Hosting.ErrorHandling;

internal sealed class ErrorHandlingMiddleware(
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
        var error = options.Value.Resolve(exception) ?? exception switch
        {
            BadHttpRequestException => new ErrorInfo(ValidationFailedCode, StatusCodes.Status400BadRequest),
            _ => null,
        };

        if (error is null)
        {
            logger.LogError(exception, "Unhandled exception while processing the request");
            error = new ErrorInfo(UnexpectedErrorCode, StatusCodes.Status500InternalServerError);
        }
        else
        {
            logger.LogInformation("Request failed with expected error {ErrorCode} ({StatusCode})", error.Code, error.StatusCode);
        }

        await ProblemResponseWriter.WriteAsync(context, error);
    }
}
