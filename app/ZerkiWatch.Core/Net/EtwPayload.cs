using System.Buffers.Binary;

namespace ZerkiWatch.Core.Net;

/// <summary>One packet seen by the Windows network trace: who (process id), how many bytes, which direction.</summary>
public readonly record struct EtwPacket(int Pid, long Size, bool IsReceive, bool SelfTraffic);

/// <summary>
/// Reads the events of the provider Microsoft-Windows-Kernel-Network (TCP and UDP, IPv4 and IPv6).
/// Every one of these events starts with: process id (4 bytes), size in bytes (4 bytes), destination address, source address.
/// </summary>
public static class EtwPayload
{
    // 10/26 = TCP send (IPv4/IPv6), 11/27 = TCP receive, 42/58 = UDP send, 43/59 = UDP receive
    public static bool TryParse(int eventId, ReadOnlySpan<byte> data, out EtwPacket packet)
    {
        packet = default;
        bool tx = eventId is 10 or 26 or 42 or 58;
        bool rx = eventId is 11 or 27 or 43 or 59;
        if (!tx && !rx) return false;
        if (data.Length < 8) return false;
        int pid = BinaryPrimitives.ReadInt32LittleEndian(data);
        long size = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4));
        bool v6 = eventId is 26 or 27 or 58 or 59;
        int alen = v6 ? 16 : 4;
        // destination = source: the PC talks to itself (no real network traffic)
        bool self = data.Length >= 8 + 2 * alen && data.Slice(8, alen).SequenceEqual(data.Slice(8 + alen, alen));
        packet = new EtwPacket(pid, size, rx, self);
        return true;
    }
}
