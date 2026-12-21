using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace ZerkiWatch.Core.Remote;

/// <summary>The addresses of this PC on the home network, and the test "does this visitor come from the home network".</summary>
public static class LanAddress
{
    private static readonly Regex VirtualName = new(
        "Virtual|VPN|TAP-Windows|Wintun|Hyper-V|VMware|VirtualBox|Bluetooth|WireGuard|Tailscale|Npcap|Pseudo|vEthernet",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Every IPv4 address of this PC on a network that is up (the certificate has to name them all), sorted, without doubles.</summary>
    public static IReadOnlyList<IPAddress> All()
    {
        var list = new List<IPAddress>();
        try
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                foreach (UnicastIPAddressInformation ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    byte[] b = ua.Address.GetAddressBytes();
                    if (b[0] == 127 || (b[0] == 169 && b[1] == 254)) continue;
                    if (!list.Contains(ua.Address)) list.Add(ua.Address);
                }
            }
        }
        catch
        {
            // a network card that answers badly: the addresses found so far are enough
        }
        list.Sort((x, y) => CompareBytes(x.GetAddressBytes(), y.GetAddressBytes()));
        return list;
    }

    /// <summary>The address to give to the iPhone: the one of the network that has a router, leaving out virtual cards (VPN, Hyper-V, VMware...). Null when there is none.</summary>
    public static IPAddress? Best()
    {
        try
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                if (VirtualName.IsMatch(ni.Description ?? "") || VirtualName.IsMatch(ni.Name ?? "")) continue;
                IPInterfaceProperties props = ni.GetIPProperties();
                bool hasRouter = false;
                foreach (GatewayIPAddressInformation gw in props.GatewayAddresses)
                {
                    if (!gw.Address.Equals(IPAddress.Any) && !gw.Address.Equals(IPAddress.IPv6Any)) hasRouter = true;
                }
                if (!hasRouter) continue;
                foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork) return ua.Address;
                }
            }
        }
        catch
        {
            // no address: the screen says so
        }
        return null;
    }

    /// <summary>True for an address of the home network (or of this PC itself): 10.x, 172.16-31.x, 192.168.x, 169.254.x, 127.x, and the same kinds in IPv6.</summary>
    public static bool IsLocal(IPAddress address)
    {
        IPAddress ip = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        if (IPAddress.IsLoopback(ip)) return true;
        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            byte[] b = ip.GetAddressBytes();
            if (b[0] == 10) return true;
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;
            if (b[0] == 192 && b[1] == 168) return true;
            if (b[0] == 169 && b[1] == 254) return true;
            return false;
        }
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6UniqueLocal;
        }
        return false;
    }

    private static int CompareBytes(byte[] a, byte[] b)
    {
        for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            int c = a[i].CompareTo(b[i]);
            if (c != 0) return c;
        }
        return a.Length.CompareTo(b.Length);
    }
}
