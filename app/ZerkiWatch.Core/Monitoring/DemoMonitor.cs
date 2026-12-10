using ZerkiWatch.Core.Apps;
using ZerkiWatch.Core.Localization;

namespace ZerkiWatch.Core.Monitoring;

/// <summary>Invented but lively numbers (the same every run): to look at the screens, and to take pictures of them in the tests. Nothing real is measured or touched.</summary>
public sealed class DemoMonitor : IMonitorSource
{
    private static readonly (string Name, double Weight)[] DemoApps =
    {
        ("Steam", 1.0), ("Google Chrome", 0.55), ("Discord", 0.12), ("Spotify", 0.09), ("Microsoft Edge", 0.07), ("Mozilla Firefox", 0.05),
        ("OneDrive", 0.03), ("Microsoft Teams", 0.02), ("Dropbox", 0.012), ("qBittorrent", 0.008), ("Windows Update", 0.004), ("Slack", 0.002),
        ("Visual Studio Code", 0.0009), ("Notepad++", 0.00004), ("@others", 0.00001),
    };

    private static readonly string[] DemoServices = { "@system", "Windows Update", "Background Intelligent Transfer Service", "DNS Client", "Microsoft Defender Antivirus Service" };

    private readonly object _lock = new();
    private readonly Random _rnd = new(42);
    private readonly List<double> _histDl = new();
    private readonly List<double> _histUl = new();
    private readonly List<double> _histCpu = new();
    private readonly List<double> _histRam = new();
    private readonly List<double> _histGpu = new();
    private Timer? _timer;
    private double _phase;
    private double _rx, _tx;

    public MonitorSnapshot Latest { get; private set; } = new();

    public event Action<MonitorSnapshot>? Updated;

    public bool Slow { get; set; }

    public IReadOnlyList<string>? WantedDisks { get; set; }

    public void Start()
    {
        lock (_lock) { for (int i = 0; i < 60; i++) Compute(); }
        _timer ??= new Timer(_ => Step(), null, 1000, 1000);
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    public void Dispose() => Stop();

    private static string Name(string raw) => raw == "@others" ? Lang.T("app.others") : raw == "@system" ? Lang.T("app.system") : raw;

    private void Step()
    {
        MonitorSnapshot snap;
        lock (_lock) snap = Compute();
        Updated?.Invoke(snap);
    }

    private MonitorSnapshot Compute()
    {
        _phase += 0.35;
        double dl = Math.Max(0.2, 94 + 38 * Math.Sin(_phase) + 12 * Math.Sin(_phase * 3.1) + _rnd.NextDouble() * 6);
        double ul = Math.Max(0.1, 6.8 + 3.2 * Math.Sin(_phase * 0.8 + 1) + _rnd.NextDouble());
        _histDl.Add(dl);
        _histUl.Add(ul);
        while (_histDl.Count > 40) _histDl.RemoveAt(0);
        while (_histUl.Count > 40) _histUl.RemoveAt(0);
        _rx += dl * 1e6 / 8;
        _tx += ul * 1e6 / 8;
        var apps = DemoApps.Select((a, i) => new AppRow(Name(a.Name), Math.Round((i == 0 ? dl * 0.62 : dl * 0.4 * a.Weight) + (i == 0 ? ul * 0.5 : 0), 6)))
            .OrderByDescending(a => a.Mbps).ToList();
        apps.Add(new AppRow("Adobe Updater", 0));
        var svcs = DemoServices.Select((n, i) => new AppRow(Name(n), Math.Round(dl * 0.03 / (i + 1) + 0.0004, 6))).OrderByDescending(a => a.Mbps).ToList();
        double cpu = 34 + 22 * Math.Sin(_phase * 0.7) + _rnd.NextDouble() * 5;
        double ram = 61 + 4 * Math.Sin(_phase * 0.2);
        double gpu = 41 + 24 * Math.Sin(_phase * 0.55 + 2) + _rnd.NextDouble() * 6;
        Keep(_histCpu, cpu);
        Keep(_histRam, ram);
        Keep(_histGpu, gpu);
        var snap = new MonitorSnapshot
        {
            TimeUtc = DateTime.UtcNow,
            DlMbps = dl,
            UlMbps = ul,
            HistDl = _histDl.ToArray(),
            HistUl = _histUl.ToArray(),
            TotalRxBytes = _rx,
            TotalTxBytes = _tx,
            AdapterName = "Ethernet",
            LinkMbps = 1000,
            Apps = apps,
            Services = svcs,
            EtwStatus = "ok",
            CpuPercent = cpu,
            RamPercent = ram,
            RamUsedBytes = (long)(ram / 100 * 32L * 1024 * 1024 * 1024),
            RamTotalBytes = 32L * 1024 * 1024 * 1024,
            HistCpu = _histCpu.ToArray(),
            HistRam = _histRam.ToArray(),
            HistGpu = _histGpu.ToArray(),
            Hardware = DemoHardware(gpu),
        };
        Latest = snap;
        return snap;
    }

    private const double GiB = 1024.0 * 1024 * 1024;

    private static void Keep(List<double> list, double v)
    {
        list.Add(v);
        while (list.Count > 60) list.RemoveAt(0);
    }

    private static string Pick(string fr, string en) => Lang.Code == "fr" ? fr : en;

    private HardwareSample DemoHardware(double gpu)
    {
        double vram = (3.1 + 0.6 * Math.Sin(_phase * 0.15)) * GiB;
        var all = new List<DiskInfo>
        {
            new("C:", "Windows", false, (long)(465.7 * GiB), (long)(301.4 * GiB), true, Math.Max(0, 9 + 8 * Math.Sin(_phase * 1.3) + _rnd.NextDouble() * 4), 38e6 + 14e6 * Math.Sin(_phase * 1.1), 12e6 + 6e6 * Math.Sin(_phase * 0.9)),
            new("D:", Pick("Jeux", "Games"), false, (long)(1862.6 * GiB), (long)(1262.0 * GiB), true, 1.5 + _rnd.NextDouble() * 3, 4.2e6 + 2e6 * Math.Sin(_phase * 0.6), 0.3e6),
            new("F:", Pick("Donn\u00e9es", "Data"), false, (long)(931.5 * GiB), (long)(864.0 * GiB), true, 0, 0, 0),
        };
        var removable = new DriveEntry("E:", "USB", true, (long)(58.4 * GiB));
        var drives = all.Select(d => new DriveEntry(d.Letter, d.Label, d.Removable, d.TotalBytes)).Append(removable).OrderBy(d => d.Letter, StringComparer.Ordinal).ToList();
        IReadOnlyList<string>? want = WantedDisks;
        IReadOnlyList<DiskInfo> shown = want == null ? all : want.Select(l => all.FirstOrDefault(d => d.Letter == l)).Where(d => d != null).Select(d => d!).ToList();
        return new HardwareSample
        {
            GpuAvailable = true,
            GpuPercent = Math.Max(0, Math.Min(100, gpu)),
            GpuName = "NVIDIA GeForce RTX 4070",
            VramUsedBytes = vram,
            VramTotalBytes = 12 * GiB,
            Disks = shown,
            AllDrives = drives,
        };
    }
}
