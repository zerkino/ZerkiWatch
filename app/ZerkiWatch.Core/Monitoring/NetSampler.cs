using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;

namespace ZerkiWatch.Core.Monitoring;

/// <summary>
/// Download and upload speed of the active network cards, from their byte counters (port of Update-Adapters and the first half of Update-Mon).
/// Virtual cards (VPN, Hyper-V, VMware...) are left out, and the cards with a default gateway are preferred.
/// </summary>
public sealed class NetSampler
{
    private static readonly Regex Virtual = new("Virtual|VPN|TAP-Windows|Wintun|Hyper-V|VMware|VirtualBox|Bluetooth|WireGuard|Tailscale|Npcap|Pseudo|vEthernet", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private List<NetworkInterface> _adapters = new();
    private string _signature = "";
    private readonly Dictionary<string, (long Rx, long Tx)> _previous = new();
    private long _lastStamp = Stopwatch.GetTimestamp();
    private int _tick;

    /// <summary>Names of the cards that are counted ("" when there is none).</summary>
    public string AdapterName { get; private set; } = "";

    /// <summary>Speed of the link in Mbps (0 when unknown).</summary>
    public double LinkMbps { get; private set; }

    public double TotalRxBytes { get; private set; }

    public double TotalTxBytes { get; private set; }

    /// <summary>The cards that are counted: up, not loopback or tunnel, not virtual, with a default gateway when there is one.</summary>
    public static List<NetworkInterface> PickAdapters()
    {
        var real = new List<NetworkInterface>();
        var realWithGateway = new List<NetworkInterface>();
        var anyWithGateway = new List<NetworkInterface>();
        try
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                bool hasGateway = false;
                try
                {
                    foreach (GatewayIPAddressInformation gw in ni.GetIPProperties().GatewayAddresses)
                    {
                        string a = gw.Address.ToString();
                        if (a != "0.0.0.0" && a != "::") hasGateway = true;
                    }
                }
                catch { }
                if (hasGateway) anyWithGateway.Add(ni);
                if (Virtual.IsMatch(ni.Description)) continue;
                real.Add(ni);
                if (hasGateway) realWithGateway.Add(ni);
            }
        }
        catch { }
        if (realWithGateway.Count > 0) return realWithGateway;
        if (real.Count > 0) return real;
        return anyWithGateway;   // only virtual cards are up (VPN, virtual machine): better than showing nothing
    }

    private void RefreshAdapters()
    {
        _adapters = PickAdapters();
        string sig = string.Join(",", _adapters.Select(a => a.Id));
        if (sig != _signature)
        {
            _signature = sig;
            _previous.Clear();
        }
        if (_adapters.Count > 0)
        {
            AdapterName = string.Join(", ", _adapters.Select(a => a.Name));
            double sp = 0;
            foreach (NetworkInterface ni in _adapters)
            {
                try { if (ni.Speed > sp && ni.Speed < 1e12) sp = ni.Speed; } catch { }
            }
            LinkMbps = sp / 1e6;
        }
        else
        {
            AdapterName = "";
            LinkMbps = 0;
        }
    }

    /// <summary>Speed since the previous call, in Mbps.</summary>
    public (double DlMbps, double UlMbps) Sample()
    {
        _tick++;
        if ((_tick - 1) % 5 == 0) RefreshAdapters();
        long now = Stopwatch.GetTimestamp();
        double dt = Math.Max(0.25, Stopwatch.GetElapsedTime(_lastStamp, now).TotalSeconds);
        _lastStamp = now;

        double drx = 0, dtx = 0;
        foreach (NetworkInterface ni in _adapters)
        {
            try
            {
                IPInterfaceStatistics st = ni.GetIPStatistics();   // 64-bit counters, IPv4 and IPv6 together
                long r = st.BytesReceived;
                long t = st.BytesSent;
                if (_previous.TryGetValue(ni.Id, out var old))
                {
                    drx += Math.Max(0, r - old.Rx);
                    dtx += Math.Max(0, t - old.Tx);
                }
                _previous[ni.Id] = (r, t);
            }
            catch { }
        }
        TotalRxBytes += drx;
        TotalTxBytes += dtx;
        double rxm = drx * 8.0 / 1_000_000.0 / dt;
        double txm = dtx * 8.0 / 1_000_000.0 / dt;
        if (rxm > 20000) rxm = 0;   // a counter that jumped: not a real speed
        if (txm > 20000) txm = 0;
        return (rxm, txm);
    }
}
