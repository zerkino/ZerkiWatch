using ZerkiWatch.Core.Apps;
using ZerkiWatch.Core.Diagnostics;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Net;

namespace ZerkiWatch.Core.Monitoring;

/// <summary>Measures network speed, per-application traffic, processor and memory once per second on a background thread.</summary>
public sealed class MonitorService : IMonitorSource
{
    private readonly NetSampler _net = new();
    private readonly SystemSampler _sys = new();
    private readonly EtwMonitor _etw = new();
    private readonly ProcessNames _names = new();
    private readonly AppUsage _usage = new();
    private readonly List<double> _histDl = new();
    private readonly List<double> _histUl = new();
    private IReadOnlyDictionary<int, List<string>> _services = new Dictionary<int, List<string>>();
    private DateTime _servicesAt = DateTime.MinValue;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public MonitorService()
    {
        _etw.Names = _names;
    }

    public MonitorSnapshot Latest { get; private set; } = new();

    public event Action<MonitorSnapshot>? Updated;

    public EtwMonitor Etw => _etw;

    public void Start()
    {
        if (_loop != null) return;
        _etw.Start();
        _cts = new CancellationTokenSource();
        CancellationToken ct = _cts.Token;
        _loop = Task.Run(() => Loop(ct));
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _loop?.Wait(3000); } catch { }
        _loop = null;
        _etw.Stop();
    }

    public void Dispose() => Stop();

    private async Task Loop(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                try { Tick(); }
                catch (Exception ex) { AppLog.Error("monitor tick", ex); }
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>One measure (public so that tests can drive it).</summary>
    public MonitorSnapshot Tick()
    {
        DateTime nowUtc = DateTime.UtcNow;
        (double dl, double ul) = _net.Sample();
        Push(_histDl, dl);
        Push(_histUl, ul);

        if ((nowUtc - _servicesAt).TotalSeconds > 30)
        {
            _servicesAt = nowUtc;
            try { _services = ServiceMap.Running(); } catch { }
        }
        EtwSnapshot snap = _etw.Take();
        _usage.Update(snap, _names.Label, _services, Lang.T("app.system"), Lang.T("app.others"), nowUtc);

        (long ramUsed, long ramTotal, double ramPct) = _sys.Memory();
        var s = new MonitorSnapshot
        {
            TimeUtc = nowUtc,
            DlMbps = dl,
            UlMbps = ul,
            HistDl = _histDl.ToArray(),
            HistUl = _histUl.ToArray(),
            TotalRxBytes = _net.TotalRxBytes,
            TotalTxBytes = _net.TotalTxBytes,
            AdapterName = _net.AdapterName,
            LinkMbps = _net.LinkMbps,
            Apps = _usage.Apps,
            Services = _usage.Services,
            EtwStatus = _etw.Status,
            CpuPercent = _sys.CpuPercent(),
            RamPercent = ramPct,
            RamUsedBytes = ramUsed,
            RamTotalBytes = ramTotal,
        };
        Latest = s;
        Updated?.Invoke(s);
        return s;
    }

    private static void Push(List<double> list, double v)
    {
        list.Add(v);
        while (list.Count > 40) list.RemoveAt(0);
    }
}
