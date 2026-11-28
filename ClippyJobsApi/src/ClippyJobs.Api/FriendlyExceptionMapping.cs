using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Common.ErrorHandling;

namespace ClippyJobs.Api;

internal static class FriendlyExceptionMapping
{
    public static ErrorMappingOptions MapFriendlyExceptions(this ErrorMappingOptions options) =>
        options.Map<FriendlyException>(e => new ErrorInfo(e.Code, e.StatusCode, e.Errors));
}
