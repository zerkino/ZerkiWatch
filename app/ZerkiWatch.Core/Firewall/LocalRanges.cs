using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Numerics;

namespace ZerkiWatch.Core.Firewall;

/// <summary>
/// "Everything except the local network" as address ranges (port of Get-LocalOnlyRanges of the PowerShell version).
/// The Windows Firewall blocks these ranges in both directions: the router, the NAS, the printer and the other devices keep working.
/// </summary>
public static class LocalRanges
{
    public static readonly string[] V4Allowed = { "0.0.0.0/8", "10.0.0.0/8", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12", "192.168.0.0/16", "224.0.0.0/3" };

    public static readonly string[] V6Allowed = { "::/128", "::1/128", "fc00::/7", "fe80::/10", "ff00::/8" };

    /// <summary>The ranges to block, "a-b" or "a", IPv4 first then IPv6.</summary>
    public static List<string> Compute(IEnumerable<string>? extraV4 = null, IEnumerable<string>? extraV6 = null, IEnumerable<string>? globalV6OfThisPc = null)
    {
        var v4 = V4Allowed.Concat(extraV4 ?? Array.Empty<string>()).ToList();
        var v6 = V6Allowed.Concat(extraV6 ?? Array.Empty<string>()).Concat(globalV6OfThisPc ?? GetGlobalV6Prefixes()).ToList();
        var res = new List<string>();
        res.AddRange(Block(v4, 32, 4));
        res.AddRange(Block(v6, 128, 16));
        return res;
    }

    /// <summary>The public IPv6 prefixes (2xxx: / 3xxx:, /64 or longer) of the active network cards: they are the local network too.</summary>
    public static List<string> GetGlobalV6Prefixes()
    {
        var res = new List<string>();
        try
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                foreach (UnicastIPAddressInformation ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetworkV6) continue;
                    string a = ua.Address.ToString();
                    if ((a.StartsWith('2') || a.StartsWith('3')) && ua.PrefixLength >= 64)
                    {
                        string p = a + "/" + ua.PrefixLength;
                        if (!res.Contains(p)) res.Add(p);
                    }
                }
            }
        }
        catch { }
        return res;
    }

    private static IEnumerable<string> Block(IEnumerable<string> allowedCidrs, int bits, int byteLen)
    {
        var allowed = allowedCidrs.Select(c => Interval(c, bits)).ToList();
        foreach ((BigInteger start, BigInteger end) in Complement(allowed, bits))
        {
            string a = ToAddress(start, byteLen);
            string b = ToAddress(end, byteLen);
            yield return a == b ? a : a + "-" + b;
        }
    }

    /// <summary>First and last address of "a.b.c.d/n" (or of a single address).</summary>
    public static (BigInteger Start, BigInteger End) Interval(string cidr, int bits)
    {
        string[] parts = cidr.Split('/');
        BigInteger ip = ToBig(parts[0]);
        int prefix = parts.Length > 1 ? int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) : bits;
        BigInteger size = BigInteger.Pow(2, bits - prefix);
        BigInteger start = BigInteger.Divide(ip, size) * size;
        return (start, start + size - BigInteger.One);
    }

    /// <summary>Every address that is in none of the intervals.</summary>
    public static List<(BigInteger Start, BigInteger End)> Complement(IEnumerable<(BigInteger Start, BigInteger End)> intervals, int bits)
    {
        BigInteger max = BigInteger.Pow(2, bits) - BigInteger.One;
        BigInteger cursor = BigInteger.Zero;
        var res = new List<(BigInteger, BigInteger)>();
        foreach ((BigInteger s, BigInteger e) in intervals.OrderBy(i => i.Start))
        {
            if (s > cursor) res.Add((cursor, s - BigInteger.One));
            BigInteger next = e + BigInteger.One;
            if (next > cursor) cursor = next;
        }
        if (cursor <= max) res.Add((cursor, max));
        return res;
    }

    /// <summary>True when the address is inside one of the "a-b" / "a" ranges (same family only).</summary>
    public static bool Contains(IEnumerable<string> ranges, string ip)
    {
        IPAddress addr = IPAddress.Parse(ip);
        BigInteger x = ToBig(ip);
        foreach (string r in ranges)
        {
            string[] p = r.Split('-');
            IPAddress a = IPAddress.Parse(p[0]);
            if (a.AddressFamily != addr.AddressFamily) continue;
            BigInteger lo = ToBig(p[0]);
            BigInteger hi = p.Length > 1 ? ToBig(p[1]) : lo;
            if (x >= lo && x <= hi) return true;
        }
        return false;
    }

    private static BigInteger ToBig(string ip) => new(IPAddress.Parse(ip).GetAddressBytes(), isUnsigned: true, isBigEndian: true);

    private static string ToAddress(BigInteger n, int byteLen)
    {
        byte[] raw = n.ToByteArray(isUnsigned: true, isBigEndian: true);
        byte[] bytes = new byte[byteLen];
        Array.Copy(raw, 0, bytes, byteLen - raw.Length, raw.Length);
        return new IPAddress(bytes).ToString();
    }
}
