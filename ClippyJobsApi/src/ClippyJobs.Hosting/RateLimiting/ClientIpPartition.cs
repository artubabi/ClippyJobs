using System.Net;
using System.Net.Sockets;

namespace ClippyJobs.Hosting.RateLimiting;

public static class ClientIpPartition
{
    private const string UnknownClient = "unknown";
    private const int Ipv6PrefixBytes = 8;

    public static string KeyFor(IPAddress? address)
    {
        if (address is null)
        {
            return UnknownClient;
        }

        var normalised = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        if (normalised.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return normalised.ToString();
        }

        var bytes = normalised.GetAddressBytes();
        Array.Clear(bytes, Ipv6PrefixBytes, bytes.Length - Ipv6PrefixBytes);
        return $"{new IPAddress(bytes)}/64";
    }
}
