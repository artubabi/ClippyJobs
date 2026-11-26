using Microsoft.AspNetCore.Http;

namespace ClippyJobs.Hosting.Correlation;

internal sealed class CorrelationIdAccessor(IHttpContextAccessor httpContextAccessor) : ICorrelationIdAccessor
{
    public string? CorrelationId =>
        httpContextAccessor.HttpContext?.Items[CorrelationIdMiddleware.ItemKey] as string;
}
