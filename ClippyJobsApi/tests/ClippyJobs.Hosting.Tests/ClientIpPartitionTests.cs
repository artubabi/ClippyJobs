using System.Net;
using ClippyJobs.Hosting.RateLimiting;

namespace ClippyJobs.Hosting.Tests;

public class ClientIpPartitionTests
{
    [Fact]
    public void An_unknown_address_has_its_own_partition()
    {
        Assert.Equal("unknown", ClientIpPartition.KeyFor(null));
    }

    [Fact]
    public void An_ipv4_address_is_its_own_partition()
    {
        Assert.Equal("203.0.113.9", ClientIpPartition.KeyFor(IPAddress.Parse("203.0.113.9")));
    }

    [Fact]
    public void An_ipv4_address_mapped_into_ipv6_is_the_same_partition_as_the_ipv4_address()
    {
        Assert.Equal(ClientIpPartition.KeyFor(IPAddress.Parse("203.0.113.9")), ClientIpPartition.KeyFor(IPAddress.Parse("::ffff:203.0.113.9")));
    }

    [Fact]
    public void Addresses_of_the_same_ipv6_subnet_share_one_partition_so_a_client_cannot_rotate_through_its_prefix()
    {
        var first = ClientIpPartition.KeyFor(IPAddress.Parse("2001:db8:abcd:12::1"));
        var second = ClientIpPartition.KeyFor(IPAddress.Parse("2001:db8:abcd:12:ffff:ffff:ffff:ffff"));

        Assert.Equal(first, second);
    }

    [Fact]
    public void Different_ipv6_subnets_are_different_partitions()
    {
        Assert.NotEqual(
            ClientIpPartition.KeyFor(IPAddress.Parse("2001:db8:abcd:12::1")),
            ClientIpPartition.KeyFor(IPAddress.Parse("2001:db8:abcd:13::1")));
    }

    [Fact]
    public void An_ipv6_partition_cannot_collide_with_an_ipv4_one()
    {
        Assert.EndsWith("/64", ClientIpPartition.KeyFor(IPAddress.Parse("2001:db8::1")), StringComparison.Ordinal);
    }
}
