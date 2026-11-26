using ClippyJobs.Core.Domain.Exceptions;
using ClippyJobs.Hosting.ErrorHandling;

namespace ClippyJobs.Api;

internal static class FriendlyExceptionMapping
{
    /// <summary>Maps <see cref="FriendlyException"/> (and its subclasses) to its code, status and field errors.</summary>
    public static ErrorMappingOptions MapFriendlyExceptions(this ErrorMappingOptions options) =>
        options.Map<FriendlyException>(e => new ErrorInfo(e.Code, e.StatusCode, e.Errors));
}
