using Xunit;
using ZerkiWatch.Core.Firewall;

namespace ZerkiWatch.Tests;

public class LocalRangesTests
{
    private static readonly List<string> Ranges = LocalRanges.Compute(null, null, Array.Empty<string>());

    [Fact]
    public void SixIpv4AndThreeIpv6Ranges()
    {
        Assert.Equal(6, Ranges.Count(r => !r.Contains(':')));
        Assert.Equal(3, Ranges.Count(r => r.Contains(':')));
    }

    [Theory]
    [InlineData("10.1.2.3")]
    [InlineData("192.168.1.1")]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.1.1")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("224.0.0.251")]
    [InlineData("239.255.255.250")]
    [InlineData("::1")]
    [InlineData("fe80::1")]
    [InlineData("fd12:3456::1")]
    [InlineData("ff02::fb")]
    public void LocalAddressesStayReachable(string ip) => Assert.False(LocalRanges.Contains(Ranges, ip));

    [Theory]
    [InlineData("1.1.1.1")]
    [InlineData("8.8.8.8")]
    [InlineData("93.184.216.34")]
    [InlineData("172.15.255.255")]
    [InlineData("172.32.0.0")]
    [InlineData("192.169.0.1")]
    [InlineData("100.64.0.1")]
    [InlineData("2606:4700:4700::1111")]
    [InlineData("2001:db8::1")]
    public void InternetAddressesAreBlocked(string ip) => Assert.True(LocalRanges.Contains(Ranges, ip));

    [Fact]
    public void ThePublicIpv6PrefixOfThisPcStaysReachable()
    {
        List<string> r = LocalRanges.Compute(null, null, new[] { "2a01:e0a:1234:5600::/64" });
        Assert.False(LocalRanges.Contains(r, "2a01:e0a:1234:5600::42"));
        Assert.True(LocalRanges.Contains(r, "2a01:e0a:1234:5700::1"));
    }

    [Fact]
    public void ExtraRangesAreAddedToTheLocalNetwork()
    {
        List<string> r = LocalRanges.Compute(new[] { "100.64.0.0/10" }, null, Array.Empty<string>());   // for example Tailscale
        Assert.False(LocalRanges.Contains(r, "100.64.0.1"));
        Assert.True(LocalRanges.Contains(r, "100.128.0.1"));
    }
}
