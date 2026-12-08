using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ZerkiWatch.Core.Net;

/// <summary>"Is Internet reachable?" and "does the router answer?" (port of Test-Internet and Test-Box). Worst case 2 s: the targets are tried at the same time.</summary>
public static class NetProbe
{
    private static readonly (string Ip, int Port)[] InternetTargets =
    {
        ("1.1.1.1", 443),
        ("8.8.8.8", 443),
        ("2606:4700:4700::1111", 443),
    };

    public static async Task<bool> TestInternetAsync(int timeoutMs = 2000)
    {
        using var cts = new CancellationTokenSource(timeoutMs);
        var tasks = InternetTargets.Select(t => TryConnectAsync(IPAddress.Parse(t.Ip), t.Port, cts.Token)).ToList();
        while (tasks.Count > 0)
        {
            Task<bool> done = await Task.WhenAny(tasks).ConfigureAwait(false);
            tasks.Remove(done);
            if (await done.ConfigureAwait(false))
            {
                cts.Cancel();
                return true;
            }
        }
        return false;
    }

    private static async Task<bool> TryConnectAsync(IPAddress ip, int port, CancellationToken ct)
    {
        try
        {
            using var c = new TcpClient(ip.AddressFamily);
            await c.ConnectAsync(ip, port, ct).ConfigureAwait(false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>The router (box): up to 3 default gateways are pinged at the same time, the first answer wins.</summary>
    public static async Task<bool> TestBoxAsync(int timeoutMs = 2000)
    {
        List<string> gateways = GetGatewayList().Take(3).ToList();
        if (gateways.Count == 0) return false;
        var tasks = gateways.Select(g => PingAsync(g, timeoutMs)).ToList();
        while (tasks.Count > 0)
        {
            Task<bool> done = await Task.WhenAny(tasks).ConfigureAwait(false);
            tasks.Remove(done);
            if (await done.ConfigureAwait(false)) return true;
        }
        return false;
    }

    private static async Task<bool> PingAsync(string ip, int timeoutMs)
    {
        try
        {
            using var p = new Ping();
            PingReply r = await p.SendPingAsync(ip, timeoutMs).ConfigureAwait(false);
            return r.Status == IPStatus.Success;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>IPv4 default gateways of the active network cards.</summary>
    public static List<string> GetGatewayList()
    {
        var res = new List<string>();
        try
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (GatewayIPAddressInformation ga in ni.GetIPProperties().GatewayAddresses)
                {
                    if (ga.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    string s = ga.Address.ToString();
                    if (s != "0.0.0.0" && !res.Contains(s)) res.Add(s);
                }
            }
        }
        catch { }
        return res;
    }
}
