using System.Globalization;
using ZerkiWatch.Core.Diagnostics;

namespace ZerkiWatch.Core.History;

/// <summary>One line of the ranking: an application or a Windows service and what it received and sent.</summary>
public sealed record TopRow(bool Service, string Name, double Rx, double Tx)
{
    public double Total => Rx + Tx;
}

/// <summary>
/// What every application and every Windows service received and sent, day by day (apps.csv, the file of the PowerShell version):
/// the lines are <c>yyyy-MM-dd,A,name,rx,tx</c> (A for an application, S for a service). Days older than 35 are forgotten.
/// </summary>
public sealed class AppTotals
{
    public const int KeepDays = 35;

    private const double SaveSeconds = 300;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly object _lock = new();
    private readonly string _directory;
    private readonly SortedDictionary<string, Bytes> _rows = new(StringComparer.Ordinal);   // "yyyy-MM-dd|A|name"
    private bool _dirty;
    private DateTime _savedUtc = DateTime.UtcNow;

    public AppTotals(string directory)
    {
        _directory = directory;
        FilePath = Path.Combine(directory, "apps.csv");
    }

    public string FilePath { get; }

    public int Count
    {
        get
        {
            lock (_lock) return _rows.Count;
        }
    }

    /// <summary>A name cannot hold the characters that separate the fields of the file; it is cut at 60 letters.</summary>
    public static string CleanName(string name)
    {
        string s = name.Replace(',', ' ').Replace('|', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (s.Length > 60) s = s.Substring(0, 60);
        return s.Length == 0 ? "?" : s;
    }

    private static string CutDay(DateTime todayLocal) => HistoryStore.DayKey(todayLocal.Date.AddDays(-(KeepDays - 1)));

    public void Load(DateTime todayLocal)
    {
        lock (_lock)
        {
            _rows.Clear();
            _dirty = false;
            try
            {
                if (!File.Exists(FilePath)) return;
                string cut = CutDay(todayLocal);
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    string[] p = line.Split(',');
                    if (p.Length < 5 || p[0].Length != 10) continue;
                    if (string.CompareOrdinal(p[0], cut) < 0) continue;
                    if (p[1] != "A" && p[1] != "S") continue;
                    if (!double.TryParse(p[3], NumberStyles.Float, Inv, out double rx)) continue;
                    if (!double.TryParse(p[4], NumberStyles.Float, Inv, out double tx)) continue;
                    _rows[p[0] + "|" + p[1] + "|" + p[2]] = new Bytes(rx, tx);
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("app totals read", ex);
            }
        }
    }

    private volatile bool _recording = true;

    /// <summary>
    /// False = nothing new is added (the "continuous totals" switch of the settings is off): what was recorded stays, the ranking just stops growing.
    /// The measures run on another thread than the screens, hence volatile.
    /// </summary>
    public bool Recording
    {
        get => _recording;
        set => _recording = value;
    }

    /// <summary>Adds what a program moved (any thread).</summary>
    public void Add(DateTime dayLocal, bool service, string name, double rx, double tx)
    {
        if (!_recording || rx + tx <= 0) return;
        string key = HistoryStore.DayKey(dayLocal) + "|" + (service ? "S" : "A") + "|" + CleanName(name);
        lock (_lock)
        {
            _rows.TryGetValue(key, out Bytes old);
            _rows[key] = new Bytes(old.Rx + rx, old.Tx + tx);
            _dirty = true;
        }
    }

    public void Save(DateTime todayLocal)
    {
        lock (_lock)
        {
            try
            {
                Directory.CreateDirectory(_directory);
                string cut = CutDay(todayLocal);
                var old = _rows.Keys.Where(k => string.CompareOrdinal(k.Substring(0, 10), cut) < 0).ToList();
                foreach (string k in old) _rows.Remove(k);
                var lines = new List<string>(_rows.Count);
                foreach (KeyValuePair<string, Bytes> kv in _rows)
                {
                    string[] p = kv.Key.Split('|');
                    lines.Add(p[0] + "," + p[1] + "," + p[2] + "," + kv.Value.Rx.ToString("0", Inv) + "," + kv.Value.Tx.ToString("0", Inv));
                }
                File.WriteAllLines(FilePath, lines);
                _dirty = false;
                _savedUtc = DateTime.UtcNow;
            }
            catch (Exception ex)
            {
                AppLog.Error("app totals write", ex);
            }
        }
    }

    public void SaveIfDue(DateTime nowUtc, DateTime todayLocal)
    {
        bool due;
        lock (_lock) due = _dirty && (nowUtc - _savedUtc).TotalSeconds > SaveSeconds;
        if (due) Save(todayLocal);
    }

    /// <summary>The programs that used the network the most during the last <paramref name="days"/> days (today counts as one), the biggest first.</summary>
    public IReadOnlyList<TopRow> Top(int days, DateTime todayLocal, int count = 10)
    {
        string from = HistoryStore.DayKey(todayLocal.Date.AddDays(-(Math.Max(1, days) - 1)));
        var sums = new Dictionary<string, Bytes>(StringComparer.Ordinal);
        lock (_lock)
        {
            foreach (KeyValuePair<string, Bytes> kv in _rows)
            {
                if (string.CompareOrdinal(kv.Key.Substring(0, 10), from) < 0) continue;
                string who = kv.Key.Substring(11);   // "A|name"
                sums.TryGetValue(who, out Bytes old);
                sums[who] = new Bytes(old.Rx + kv.Value.Rx, old.Tx + kv.Value.Tx);
            }
        }
        return sums
            .Select(kv => new TopRow(kv.Key[0] == 'S', kv.Key.Substring(2), Math.Round(kv.Value.Rx), Math.Round(kv.Value.Tx)))
            .OrderByDescending(r => r.Total)
            .ThenBy(r => r.Name, StringComparer.Ordinal)
            .Take(count)
            .ToList();
    }

    /// <summary>Replaces everything (the demo and the tests).</summary>
    public void Import(IEnumerable<(DateTime Day, bool Service, string Name, double Rx, double Tx)> rows)
    {
        lock (_lock)
        {
            _rows.Clear();
        }
        foreach (var r in rows) Add(r.Day, r.Service, r.Name, r.Rx, r.Tx);
    }
}
