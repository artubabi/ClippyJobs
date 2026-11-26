using ClippyJobs.Core.Domain.Exceptions;
using ClippyJobs.Hosting.ErrorHandling;

namespace ClippyJobs.Api;

internal static class FriendlyExceptionMapping
{
    public static ErrorMappingOptions MapFriendlyExceptions(this ErrorMappingOptions options) =>
        options.Map<FriendlyException>(e => new ErrorInfo(e.Code, e.StatusCode, e.Errors));
}
