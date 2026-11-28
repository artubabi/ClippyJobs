using System.Net;

namespace ClippyJobs.Common.RateLimiting;

public static class RouteGuidPartition
{
    public static string KeyFor(object? routeValue, IPAddress? clientAddress) =>
        Guid.TryParse(routeValue?.ToString(), out var id)
            ? $"id:{id:D}"
            : $"ip:{ClientIpPartition.KeyFor(clientAddress)}";
}
