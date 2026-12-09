using ZerkiWatch.Core.Apps;

namespace ZerkiWatch.Core.Monitoring;

/// <summary>Everything the screens show, measured once per second.</summary>
public sealed record MonitorSnapshot
{
    public DateTime TimeUtc { get; init; } = DateTime.UtcNow;

    public double DlMbps { get; init; }

    public double UlMbps { get; init; }

    /// <summary>The last 40 download speeds (oldest first), for the small curves.</summary>
    public IReadOnlyList<double> HistDl { get; init; } = Array.Empty<double>();

    public IReadOnlyList<double> HistUl { get; init; } = Array.Empty<double>();

    public double TotalRxBytes { get; init; }

    public double TotalTxBytes { get; init; }

    public string AdapterName { get; init; } = "";

    public double LinkMbps { get; init; }

    public IReadOnlyList<AppRow> Apps { get; init; } = Array.Empty<AppRow>();

    public IReadOnlyList<AppRow> Services { get; init; } = Array.Empty<AppRow>();

    /// <summary>"ok", "starting" or the reason why the per-application trace is not running.</summary>
    public string EtwStatus { get; init; } = "starting";

    public double CpuPercent { get; init; }

    public double RamPercent { get; init; }

    public long RamUsedBytes { get; init; }

    public long RamTotalBytes { get; init; }
}

/// <summary>Where the numbers come from: the real measures, or invented ones for the demo.</summary>
public interface IMonitorSource : IDisposable
{
    MonitorSnapshot Latest { get; }

    event Action<MonitorSnapshot>? Updated;

    void Start();

    void Stop();
}
