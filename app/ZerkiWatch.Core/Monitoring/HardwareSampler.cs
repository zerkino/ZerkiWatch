using ZerkiWatch.Core.Config;
using ZerkiWatch.Core.Diagnostics;

namespace ZerkiWatch.Core.Monitoring;

/// <summary>A disk that exists on this computer (for the list where the person chooses which disks to show).</summary>
public sealed record DriveEntry(string Letter, string Label, bool Removable, long TotalBytes);

/// <summary>A disk that is shown: space and activity.</summary>
public sealed record DiskInfo(
    string Letter,
    string Label,
    bool Removable,
    long TotalBytes,
    long UsedBytes,
    bool HasActivity,
    double ActivityPercent,
    double ReadBytesPerSec,
    double WriteBytesPerSec)
{
    public double UsedPercent => TotalBytes > 0 ? Math.Max(0, Math.Min(100, 100.0 * UsedBytes / TotalBytes)) : 0;
}

/// <summary>What the hardware measures say at one moment: graphics card and disks.</summary>
public sealed record HardwareSample
{
    public static readonly HardwareSample Empty = new();

    /// <summary>False when Windows gives no load counter for the graphics card (old Windows, virtual machine, driver without counters).</summary>
    public bool GpuAvailable { get; init; }

    public double GpuPercent { get; init; }

    public string GpuName { get; init; } = "";

    public double VramUsedBytes { get; init; }

    /// <summary>0 when the driver does not tell.</summary>
    public double VramTotalBytes { get; init; }

    /// <summary>The disks that are shown (the chosen ones, else the first fixed disks).</summary>
    public IReadOnlyList<DiskInfo> Disks { get; init; } = Array.Empty<DiskInfo>();

    /// <summary>Every fixed or removable disk that is ready, sorted by letter.</summary>
    public IReadOnlyList<DriveEntry> AllDrives { get; init; } = Array.Empty<DriveEntry>();
}

/// <summary>
/// Measures the graphics card (load and video memory) and the disks (space, activity, read and write speed) on its own thread, every 1.5 seconds
/// (every 6 seconds when no window is shown). The measures are the same as in the PowerShell version: performance counters "GPU Engine",
/// "GPU Adapter Memory" and "LogicalDisk", and the registry for the name and the size of the video memory.
/// </summary>
public sealed class HardwareSampler : IDisposable
{
    private const int DefaultDiskCount = 4;
    private static readonly TimeSpan CounterRetry = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan DriveRefresh = TimeSpan.FromSeconds(3);

    private CategoryRates? _engines;
    private CategoryRates? _memory;
    private CategoryRates? _logical;
    private DateTime _enginesRetryAt = DateTime.MinValue;
    private DateTime _memoryRetryAt = DateTime.MinValue;
    private DateTime _logicalRetryAt = DateTime.MinValue;
    private DateTime _drivesAt = DateTime.MinValue;
    private List<DriveEntry> _drives = new();
    private Dictionary<string, (string Label, bool Removable, long Total, long Free)> _driveSpace = new(StringComparer.OrdinalIgnoreCase);
    private GpuAdapter? _adapter;
    private bool _adapterRead;
    private volatile string[]? _wanted;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public HardwareSample Latest { get; private set; } = HardwareSample.Empty;

    /// <summary>True while no window is shown: the measures are taken less often.</summary>
    public volatile bool Slow;

    /// <summary>The disks to show, as letters such as "C:" (null = the first fixed disks).</summary>
    public IReadOnlyList<string>? Wanted
    {
        get => _wanted;
        set => _wanted = value == null ? null : value.Select(NormalizeLetter).Where(l => l.Length > 0).Distinct().ToArray();
    }

    public void Start()
    {
        if (_loop != null) return;
        _cts = new CancellationTokenSource();
        CancellationToken ct = _cts.Token;
        _loop = Task.Run(() => Loop(ct));
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _loop?.Wait(3000); } catch { }
        _loop = null;
    }

    public void Dispose() => Stop();

    private async Task Loop(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try { Step(); }
                catch (Exception ex) { AppLog.Error("hardware step", ex); }
                await Task.Delay(Slow ? 6000 : 1500, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>"c" or "C:\" become "C:"; anything else becomes "".</summary>
    internal static string NormalizeLetter(string? s)
    {
        string t = (s ?? "").Trim().ToUpperInvariant();
        if (t.Length >= 1 && t[0] >= 'A' && t[0] <= 'Z' && (t.Length == 1 || t[1] == ':')) return t.Substring(0, 1) + ":";
        return "";
    }

    /// <summary>The "Disks=C:,D:" line of the settings file (same as the PowerShell version): null when there is no such line, so the default disks are shown.</summary>
    public static IReadOnlyList<string>? WantedFromConfig(ConfigFile config)
    {
        if (!config.Has("Disks")) return null;
        return config.Get("Disks").Split(',').Select(NormalizeLetter).Where(l => l.Length > 0).Distinct().ToArray();
    }

    public static void WantedToConfig(ConfigFile config, IReadOnlyList<string>? wanted)
    {
        if (wanted == null) config.Remove("Disks");
        else config.Set("Disks", string.Join(",", wanted));
    }

    /// <summary>One measure (public so that tests can drive it).</summary>
    public HardwareSample Step()
    {
        DateTime now = DateTime.UtcNow;
        if (!_adapterRead)
        {
            _adapterRead = true;
            _adapter = GpuInfo.ReadBest();
        }

        (bool gpuOk, double gpu) = ReadGpuLoad(now);
        double vramUsed = ReadVramUsed(now);
        RefreshDrives(now);
        Dictionary<string, double[]>? activity = ReadDiskActivity(now);

        List<DiskInfo> disks = BuildDisks(activity);
        var sample = new HardwareSample
        {
            GpuAvailable = gpuOk,
            GpuPercent = gpuOk ? gpu : 0,
            GpuName = _adapter?.Name ?? "",
            VramUsedBytes = vramUsed,
            VramTotalBytes = _adapter?.MemoryBytes ?? 0,
            Disks = disks,
            AllDrives = _drives,
        };
        Latest = sample;
        return sample;
    }

    private (bool Ok, double Percent) ReadGpuLoad(DateTime now)
    {
        if (now < _enginesRetryAt) return (false, 0);
        try
        {
            _engines ??= new CategoryRates("GPU Engine", ("Utilization Percentage", false));
            Dictionary<string, double[]>? rows = _engines.Read();
            if (rows == null || rows.Count == 0)
            {
                _enginesRetryAt = now + CounterRetry;
                return (false, 0);
            }
            // each instance is one process on one engine of the card ("..._engtype_3D"): add the processes up per kind of engine, and keep the busiest kind
            var perKind = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            bool any = false;
            foreach ((string name, double[] v) in rows)
            {
                int at = name.LastIndexOf("engtype_", StringComparison.OrdinalIgnoreCase);
                if (at < 0) continue;
                any = true;
                if (double.IsNaN(v[0]) || v[0] < 0) continue;
                string kind = name.Substring(at + 8);
                perKind[kind] = perKind.TryGetValue(kind, out double sum) ? sum + v[0] : v[0];
            }
            if (!any)
            {
                _enginesRetryAt = now + CounterRetry;
                return (false, 0);
            }
            double top = perKind.Count == 0 ? 0 : perKind.Values.Max();
            return (true, Math.Max(0, Math.Min(100, top)));
        }
        catch
        {
            _enginesRetryAt = now + CounterRetry;
            return (false, 0);
        }
    }

    private double ReadVramUsed(DateTime now)
    {
        if (now < _memoryRetryAt) return Latest.VramUsedBytes;
        try
        {
            _memory ??= new CategoryRates("GPU Adapter Memory", ("Dedicated Usage", true));
            Dictionary<string, double[]>? rows = _memory.Read();
            if (rows == null || rows.Count == 0)
            {
                _memoryRetryAt = now + CounterRetry;
                return 0;
            }
            double max = 0;
            foreach (double[] v in rows.Values) if (!double.IsNaN(v[0]) && v[0] > max) max = v[0];
            return max;
        }
        catch
        {
            _memoryRetryAt = now + CounterRetry;
            return 0;
        }
    }

    private void RefreshDrives(DateTime now)
    {
        if (now - _drivesAt < DriveRefresh) return;
        _drivesAt = now;
        var space = new Dictionary<string, (string Label, bool Removable, long Total, long Free)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue;
                    if (!d.IsReady) continue;
                    string letter = d.Name.Substring(0, 2).ToUpperInvariant();
                    string label = "";
                    try { label = d.VolumeLabel ?? ""; } catch { }
                    space[letter] = (label.Trim(), d.DriveType == DriveType.Removable, d.TotalSize, d.AvailableFreeSpace);
                }
                catch
                {
                    // a drive that cannot be asked right now (card removed...) is simply left out
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("drives", ex);
        }
        _driveSpace = space;
        _drives = space.OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => new DriveEntry(e.Key, e.Value.Label, e.Value.Removable, e.Value.Total)).ToList();
    }

    private Dictionary<string, double[]>? ReadDiskActivity(DateTime now)
    {
        if (now < _logicalRetryAt) return null;
        try
        {
            _logical ??= new CategoryRates("LogicalDisk", ("% Disk Time", false), ("Disk Read Bytes/sec", false), ("Disk Write Bytes/sec", false));
            Dictionary<string, double[]>? rows = _logical.Read();
            if (rows == null)
            {
                _logicalRetryAt = now + CounterRetry;
                return null;
            }
            return rows;
        }
        catch
        {
            _logicalRetryAt = now + CounterRetry;
            return null;
        }
    }

    private List<DiskInfo> BuildDisks(Dictionary<string, double[]>? activity)
    {
        string[] want;
        string[]? custom = _wanted;
        if (custom != null) want = custom;
        else
        {
            // the first four fixed disks (else the first disk of any kind)
            List<string> first = _drives.Where(d => !d.Removable).Take(DefaultDiskCount).Select(d => d.Letter).ToList();
            if (first.Count == 0 && _drives.Count > 0) first.Add(_drives[0].Letter);
            want = first.ToArray();
        }
        var list = new List<DiskInfo>();
        foreach (string letter in want)
        {
            if (!_driveSpace.TryGetValue(letter, out var sp)) continue;
            bool has = false;
            double act = 0, read = 0, write = 0;
            if (activity != null && activity.TryGetValue(letter, out double[]? v) && !double.IsNaN(v[0]))
            {
                has = true;
                act = Math.Max(0, Math.Min(100, v[0]));
                if (!double.IsNaN(v[1])) read = Math.Max(0, v[1]);
                if (!double.IsNaN(v[2])) write = Math.Max(0, v[2]);
            }
            list.Add(new DiskInfo(letter, sp.Label, sp.Removable, sp.Total, Math.Max(0, sp.Total - sp.Free), has, act, read, write));
        }
        return list;
    }
}
