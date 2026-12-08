using System.Buffers.Binary;
using Xunit;
using ZerkiWatch.Core.Net;

namespace ZerkiWatch.Tests;

public class EtwPayloadTests
{
    private static byte[] Make(int pid, uint size, byte[] daddr, byte[] saddr)
    {
        var b = new byte[8 + daddr.Length + saddr.Length + 8];
        BinaryPrimitives.WriteInt32LittleEndian(b, pid);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), size);
        daddr.CopyTo(b, 8);
        saddr.CopyTo(b, 8 + daddr.Length);
        return b;
    }

    [Fact]
    public void TcpSendIpv4()
    {
        byte[] d = Make(1234, 5000, new byte[] { 8, 8, 8, 8 }, new byte[] { 192, 168, 1, 5 });
        Assert.True(EtwPayload.TryParse(10, d, out EtwPacket p));
        Assert.Equal(1234, p.Pid);
        Assert.Equal(5000, p.Size);
        Assert.False(p.IsReceive);
        Assert.False(p.SelfTraffic);
    }

    [Theory]
    [InlineData(11, true)]
    [InlineData(43, true)]
    [InlineData(42, false)]
    public void ReceiveAndSendIdsIpv4(int id, bool receive)
    {
        byte[] d = Make(7, 1, new byte[] { 1, 2, 3, 4 }, new byte[] { 5, 6, 7, 8 });
        Assert.True(EtwPayload.TryParse(id, d, out EtwPacket p));
        Assert.Equal(receive, p.IsReceive);
    }

    [Fact]
    public void Ipv6UdpReceive()
    {
        byte[] dst = new byte[16]; dst[0] = 0x20; dst[1] = 0x01; dst[15] = 1;
        byte[] src = new byte[16]; src[0] = 0xfe; src[1] = 0x80; src[15] = 2;
        byte[] d = Make(99, 1400, dst, src);
        Assert.True(EtwPayload.TryParse(59, d, out EtwPacket p));
        Assert.Equal(99, p.Pid);
        Assert.Equal(1400, p.Size);
        Assert.True(p.IsReceive);
        Assert.False(p.SelfTraffic);
    }

    [Fact]
    public void SameSourceAndDestinationIsSelfTraffic()
    {
        byte[] a = { 127, 0, 0, 1 };
        Assert.True(EtwPayload.TryParse(10, Make(5, 10, a, a), out EtwPacket p));
        Assert.True(p.SelfTraffic);
    }

    [Fact]
    public void BigSizesDoNotOverflow()
    {
        Assert.True(EtwPayload.TryParse(11, Make(5, 4_000_000_000u, new byte[] { 1, 1, 1, 1 }, new byte[] { 2, 2, 2, 2 }), out EtwPacket p));
        Assert.Equal(4_000_000_000L, p.Size);
    }

    [Theory]
    [InlineData(12)]   // connect
    [InlineData(13)]   // disconnect
    [InlineData(14)]   // retransmit
    [InlineData(0)]
    public void OtherEventsAreIgnored(int id) => Assert.False(EtwPayload.TryParse(id, new byte[40], out _));

    [Fact]
    public void ATooShortEventIsIgnored() => Assert.False(EtwPayload.TryParse(10, new byte[6], out _));
}
