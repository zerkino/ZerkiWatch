using System.Globalization;
using ZerkiWatch.Core.Diagnostics;

namespace ZerkiWatch.Core.History;

/// <summary>The three views of the history chart.</summary>
public enum HistoryRange
{
    /// <summary>The last hour, one point per minute.</summary>
    Hour,

    /// <summary>The last 24 hours, one point per 15 minutes.</summary>
    Day,

    /// <summary>The last 7 days, one point per hour.</summary>
    Week,
}

/// <summary>
/// The curves of one view: for each point of time the average download and upload speed (Mbps), the processor, memory and graphics-card load (percent).
/// A value of -1 means that nothing was measured then (the computer was off): the curve is cut there.
/// </summary>
public sealed class HistorySeries
{
    public HistorySeries(HistoryRange range, DateTime start, int stepMinutes, double[] dl, double[] ul, double[] cpu, double[] ram, double[] gpu)
    {
        Range = range;
        Start = start;
        StepMinutes = stepMinutes;
        Dl = dl;
        Ul = ul;
        Cpu = cpu;
        Ram = ram;
        Gpu = gpu;
    }

    public HistoryRange Range { get; }

    /// <summary>Time of the first point (local time of the PC).</summary>
    public DateTime Start { get; }

    public int StepMinutes { get; }

    public int Count => Dl.Length;

    public double[] Dl { get; }

    public double[] Ul { get; }

    public double[] Cpu { get; }

    public double[] Ram { get; }

    public double[] Gpu { get; }

    public DateTime TimeOf(int index) => Start.AddMinutes((double)StepMinutes * index);

    /// <summary>True when none of the curves has a single point (a new installation, or a computer that was off for the whole period).</summary>
    public bool IsEmpty => !HasData(Dl) && !HasData(Ul) && !HasData(Cpu) && !HasData(Ram) && !HasData(Gpu);

    public static bool HasData(double[] values)
    {
        foreach (double v in values)
        {
            if (v >= 0) return true;
        }
        return false;
    }

    /// <summary>The highest value of a curve and where it is (-1 when the curve is empty).</summary>
    public static (double Value, int Index) Peak(double[] values)
    {
        double best = -1;
        int at = -1;
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] > best)
            {
                best = values[i];
                at = i;
            }
        }
        return (best, at);
    }

    /// <summary>The average of the points that have a value (-1 when there is none).</summary>
    public static double Average(double[] values)
    {
        double sum = 0;
        int n = 0;
        foreach (double v in values)
        {
            if (v < 0) continue;
            sum += v;
            n++;
        }
        return n == 0 ? -1 : sum / n;
    }
}

/// <summary>
/// The history of the last 7 days minute by minute (history.csv) and of every day (totals.csv): the two files of the PowerShell version,
/// read and written the same way, so that the data of one version is still there in the other.
/// </summary>
public sealed class HistoryStore
{
    /// <summary>Minutes are kept for 7 days, the totals of the days for ever.</summary>
    public const int KeepDays = 7;

    private const double SaveSeconds = 300;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly object _lock = new();
    private readonly string _directory;
    private readonly List<MinuteRecord> _minutes = new();
    private readonly SortedDictionary<string, Bytes> _days = new(StringComparer.Ordinal);
    private string _lastDay = "";
    private bool _daysDirty;
    private DateTime _daysSavedUtc = DateTime.UtcNow;
    private DateTime _pendingMinute;
    private Bytes _pending;

    public HistoryStore(string directory)
    {
        _directory = directory;
        HistoryFile = Path.Combine(directory, "history.csv");
        DaysFile = Path.Combine(directory, "totals.csv");
    }

    public string HistoryFile { get; }

    public string DaysFile { get; }

    /// <summary>Number of minutes in memory.</summary>
    public int Count
    {
        get
        {
            lock (_lock) return _minutes.Count;
        }
    }

    public static string DayKey(DateTime day) => day.ToString("yyyy-MM-dd", Inv);

    /// <summary>Reads the two files. Minutes older than 7 days are dropped, and the file is written again without them.</summary>
    public void Load(DateTime nowLocal)
    {
        lock (_lock)
        {
            _minutes.Clear();
            _days.Clear();
            DateTime cut = nowLocal.AddDays(-KeepDays);
            try
            {
                if (File.Exists(HistoryFile))
                {
                    string[] lines = File.ReadAllLines(HistoryFile);
                    var keep = new List<string>(lines.Length);
                    foreach (string line in lines)
                    {
                        if (!MinuteRecord.TryParse(line, out MinuteRecord record)) continue;
                        if (record.Minute < cut) continue;
                        _minutes.Add(record);
                        keep.Add(line);
                    }
                    if (keep.Count != lines.Length) File.WriteAllLines(HistoryFile, keep);
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("history read", ex);
            }
            SortMinutes();
            try
            {
                if (File.Exists(DaysFile))
                {
                    foreach (string line in File.ReadAllLines(DaysFile))
                    {
                        string[] p = line.Split(',');
                        if (p.Length < 3 || !IsDayKey(p[0])) continue;
                        if (!double.TryParse(p[1], NumberStyles.Float, Inv, out double rx)) continue;
                        if (!double.TryParse(p[2], NumberStyles.Float, Inv, out double tx)) continue;
                        _days[p[0]] = new Bytes(rx, tx);
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("totals read", ex);
            }
            _daysDirty = false;
            _lastDay = "";
        }
    }

    private void SortMinutes()
    {
        for (int i = 1; i < _minutes.Count; i++)
        {
            if (_minutes[i].Minute >= _minutes[i - 1].Minute) continue;
            _minutes.Sort((a, b) => a.Minute.CompareTo(b.Minute));
            return;
        }
    }

    private static bool IsDayKey(string key)
    {
        return key.Length == 10 && DateTime.TryParseExact(key, "yyyy-MM-dd", Inv, DateTimeStyles.None, out _);
    }

    /// <summary>Adds a minute that is over: in memory, at the end of history.csv, and in the total of its day.</summary>
    public void Append(MinuteRecord record)
    {
        lock (_lock)
        {
            _minutes.Add(record);
            try
            {
                Directory.CreateDirectory(_directory);
                File.AppendAllText(HistoryFile, record.ToLine() + Environment.NewLine);
            }
            catch (Exception ex)
            {
                AppLog.Error("history write", ex);
            }

            DateTime limit = record.Minute.AddDays(-KeepDays);
            int drop = 0;
            while (drop < _minutes.Count && _minutes[drop].Minute < limit) drop++;
            if (drop > 0) _minutes.RemoveRange(0, drop);

            string day = DayKey(record.Minute);
            _days.TryGetValue(day, out Bytes old);
            _days[day] = new Bytes(old.Rx + record.RxBytes, old.Tx + record.TxBytes);
            _daysDirty = true;

            // the bytes of this minute are in the total of the day now: they must not be counted twice as "the minute that goes on"
            if (_pendingMinute == record.Minute)
            {
                _pendingMinute = default;
                _pending = default;
            }

            // the file does not grow for ever: when the day changes it is written again without the minutes older than 7 days
            if (_lastDay.Length > 0 && _lastDay != day) WriteMinutes();
            _lastDay = day;
        }
    }

    private void WriteMinutes()
    {
        try
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllLines(HistoryFile, _minutes.Select(m => m.ToLine()));
        }
        catch (Exception ex)
        {
            AppLog.Error("history rewrite", ex);
        }
    }

    /// <summary>Writes totals.csv.</summary>
    public void SaveDays()
    {
        lock (_lock)
        {
            try
            {
                Directory.CreateDirectory(_directory);
                File.WriteAllLines(DaysFile, _days.Select(kv => kv.Key + "," + kv.Value.Rx.ToString("0", Inv) + "," + kv.Value.Tx.ToString("0", Inv)));
                _daysDirty = false;
                _daysSavedUtc = DateTime.UtcNow;
            }
            catch (Exception ex)
            {
                AppLog.Error("totals write", ex);
            }
        }
    }

    /// <summary>The totals of the days are written every 5 minutes when they have changed (and when the program ends).</summary>
    public void SaveDaysIfDue(DateTime nowUtc)
    {
        bool due;
        lock (_lock) due = _daysDirty && (nowUtc - _daysSavedUtc).TotalSeconds > SaveSeconds;
        if (due) SaveDays();
    }

    /// <summary>
    /// The bytes of the minute that is going on (not written yet): they count in the totals of the day at once,
    /// so that "today" grows second after second.
    /// </summary>
    public void SetPending(DateTime minute, double rx, double tx)
    {
        lock (_lock)
        {
            _pendingMinute = minute;
            _pending = new Bytes(rx, tx);
        }
    }

    /// <summary>
    /// Replaces everything by these minutes and these older days at once (the demo, and the tests): the two files are written in one go.
    /// The totals of the days that the minutes cover are added up from them.
    /// </summary>
    public void Import(IEnumerable<MinuteRecord> records, IEnumerable<DayTotal> olderDays)
    {
        lock (_lock)
        {
            _minutes.Clear();
            _minutes.AddRange(records);
            SortMinutes();
            _days.Clear();
            foreach (DayTotal d in olderDays) _days[DayKey(d.Day)] = new Bytes(d.Rx, d.Tx);
            foreach (MinuteRecord m in _minutes)
            {
                string day = DayKey(m.Minute);
                _days.TryGetValue(day, out Bytes old);
                _days[day] = new Bytes(old.Rx + m.RxBytes, old.Tx + m.TxBytes);
            }
            WriteMinutes();
            SaveDays();
            _lastDay = "";
        }
    }

    public IReadOnlyList<MinuteRecord> Minutes()
    {
        lock (_lock) return _minutes.ToArray();
    }

    /// <summary>The curves of a view: the average of the minutes in each point (port of Get-HistSeries).</summary>
    public HistorySeries Series(HistoryRange range, DateTime nowLocal)
    {
        int bucket;
        int n;
        switch (range)
        {
            case HistoryRange.Day:
                bucket = 15;
                n = 96;
                break;
            case HistoryRange.Week:
                bucket = 60;
                n = 168;
                break;
            default:
                bucket = 1;
                n = 60;
                break;
        }
        long end = MinuteRecord.IndexOf(nowLocal);
        long last = end - (end % bucket);
        long start = last - (long)(n - 1) * bucket;
        var sum = new double[5][];
        var count = new double[5][];
        for (int m = 0; m < 5; m++)
        {
            sum[m] = new double[n];
            count[m] = new double[n];
        }
        lock (_lock)
        {
            foreach (MinuteRecord r in _minutes)
            {
                long index = MinuteRecord.IndexOf(r.Minute);
                if (index < start) continue;
                long b = (index - start) / bucket;
                if (b < 0 || b >= n) continue;
                int at = (int)b;
                Put(sum, count, 0, at, r.DlMbps);
                Put(sum, count, 1, at, r.UlMbps);
                Put(sum, count, 2, at, r.Cpu);
                Put(sum, count, 3, at, r.Ram);
                if (r.Gpu >= 0) Put(sum, count, 4, at, r.Gpu);
            }
        }
        var curves = new double[5][];
        for (int m = 0; m < 5; m++)
        {
            curves[m] = new double[n];
            for (int i = 0; i < n; i++)
            {
                curves[m][i] = count[m][i] > 0 ? Math.Round(sum[m][i] / count[m][i], 2) : -1.0;
            }
        }
        DateTime startTime = MinuteRecord.Epoch.AddMinutes(start);
        return new HistorySeries(range, startTime, bucket, curves[0], curves[1], curves[2], curves[3], curves[4]);
    }

    private static void Put(double[][] sum, double[][] count, int metric, int at, double value)
    {
        sum[metric][at] += value;
        count[metric][at] += 1;
    }

    /// <summary>What was received and sent during a day (with the minute that is going on, when it is that day).</summary>
    public Bytes DayBytes(DateTime day)
    {
        lock (_lock)
        {
            string key = DayKey(day);
            _days.TryGetValue(key, out Bytes b);
            if (_pendingMinute != default && DayKey(_pendingMinute) == key) b = new Bytes(b.Rx + _pending.Rx, b.Tx + _pending.Tx);
            return b;
        }
    }

    /// <summary>The last days, the oldest first and today last. A day without measures is there with zeros.</summary>
    public IReadOnlyList<DayTotal> LastDays(int count, DateTime todayLocal)
    {
        var list = new List<DayTotal>(count);
        DateTime today = todayLocal.Date;
        for (int i = count - 1; i >= 0; i--)
        {
            DateTime d = today.AddDays(-i);
            Bytes b = DayBytes(d);
            list.Add(new DayTotal(d, Math.Round(b.Rx), Math.Round(b.Tx)));
        }
        return list;
    }

    /// <summary>The months that have measures, the newest first (at most <paramref name="count"/>).</summary>
    public IReadOnlyList<MonthTotal> Months(int count)
    {
        var months = new SortedDictionary<string, Bytes>(StringComparer.Ordinal);
        lock (_lock)
        {
            foreach (KeyValuePair<string, Bytes> kv in _days)
            {
                string key = kv.Key.Substring(0, 7);
                months.TryGetValue(key, out Bytes old);
                months[key] = new Bytes(old.Rx + kv.Value.Rx, old.Tx + kv.Value.Tx);
            }
            if (_pendingMinute != default)
            {
                string key = _pendingMinute.ToString("yyyy-MM", Inv);
                months.TryGetValue(key, out Bytes old);
                months[key] = new Bytes(old.Rx + _pending.Rx, old.Tx + _pending.Tx);
            }
        }
        var list = new List<MonthTotal>();
        foreach (KeyValuePair<string, Bytes> kv in months.Reverse())
        {
            if (list.Count >= count) break;
            if (!DateTime.TryParseExact(kv.Key + "-01", "yyyy-MM-dd", Inv, DateTimeStyles.None, out DateTime first)) continue;
            list.Add(new MonthTotal(first, Math.Round(kv.Value.Rx), Math.Round(kv.Value.Tx)));
        }
        return list;
    }
}
