using System.Net;
using ClippyJobs.Hosting.RateLimiting;

namespace ClippyJobs.Hosting.Tests;

public class RouteGuidPartitionTests
{
    private static readonly Guid Id = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    [Theory]
    [InlineData("0f8fad5b-d9cb-469f-a165-70867728950e")]
    [InlineData("0F8FAD5B-D9CB-469F-A165-70867728950E")]
    [InlineData("0f8fad5bd9cb469fa16570867728950e")]
    [InlineData("{0f8fad5b-d9cb-469f-a165-70867728950e}")]
    [InlineData("(0f8fad5b-d9cb-469f-a165-70867728950e)")]
    public void Every_spelling_of_a_guid_has_the_same_key(string spelling) =>
        Assert.Equal($"id:{Id:D}", RouteGuidPartition.KeyFor(spelling, IPAddress.Loopback));

    [Fact]
    public void A_missing_or_malformed_value_falls_back_to_a_prefixed_client_address()
    {
        Assert.Equal("ip:203.0.113.9", RouteGuidPartition.KeyFor(null, IPAddress.Parse("203.0.113.9")));
        Assert.Equal("ip:203.0.113.9", RouteGuidPartition.KeyFor("not-a-guid", IPAddress.Parse("203.0.113.9")));
        Assert.Equal("ip:unknown", RouteGuidPartition.KeyFor(null, null));
    }
}
