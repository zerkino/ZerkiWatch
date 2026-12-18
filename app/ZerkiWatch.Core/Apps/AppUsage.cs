using ZerkiWatch.Core.History;
using ZerkiWatch.Core.Net;

namespace ZerkiWatch.Core.Apps;

/// <summary>
/// Turns the bytes counted by the network trace into the two lists of the screens: applications and Windows services
/// (port of Update-Procs of the PowerShell version). Every process that moved at least one byte is listed.
/// </summary>
public sealed class AppUsage
{
    private readonly RowTracker _apps = new();
    private readonly RowTracker _services = new();

    public IReadOnlyList<AppRow> Apps { get; private set; } = Array.Empty<AppRow>();

    public IReadOnlyList<AppRow> Services { get; private set; } = Array.Empty<AppRow>();

    /// <summary>When set, everything that every program moves is also added to the totals of the day (apps.csv, for the ranking of the history).</summary>
    public AppTotals? Totals { get; set; }

    /// <summary>Seconds a row that went quiet stays in the list (shown "--").</summary>
    public double HoldSeconds
    {
        get => _apps.HoldSeconds;
        set { _apps.HoldSeconds = value; _services.HoldSeconds = value; }
    }

    /// <param name="snapshot">Bytes counted since the previous call.</param>
    /// <param name="labelOf">Name of the program of a process id.</param>
    /// <param name="services">Services by process id (see <see cref="ServiceMap"/>).</param>
    /// <param name="systemName">Name shown for the Windows kernel (process 4: file sharing, system).</param>
    /// <param name="othersName">Name shown for the processes that ended before their name could be read (all merged in one row).</param>
    public void Update(EtwSnapshot snapshot, Func<int, string> labelOf, IReadOnlyDictionary<int, List<string>> services, string systemName, string othersName, DateTime nowUtc)
    {
        var apps = new Dictionary<string, double>(StringComparer.Ordinal);
        var svcs = new Dictionary<string, double>(StringComparer.Ordinal);
        AppTotals? totals = Totals;
        DateTime dayLocal = nowUtc.ToLocalTime().Date;
        foreach (PidBytes row in snapshot.Rows)
        {
            double bytesPerSecond = (row.Rx + row.Tx) / snapshot.Seconds;
            if (bytesPerSecond <= 0) continue;
            double mbps = bytesPerSecond * 8.0 / 1_000_000.0;
            string key;
            Dictionary<string, double> table;
            if (row.Pid == 4)
            {
                key = systemName;
                table = svcs;
            }
            else if (services.TryGetValue(row.Pid, out List<string>? names) && names.Count > 0)
            {
                key = names[0];
                if (names.Count > 1) key += " (+" + (names.Count - 1) + ")";
                table = svcs;
            }
            else
            {
                key = labelOf(row.Pid);
                if (ProcessNames.IsEnded(key)) key = othersName;
                table = apps;
            }
            table[key] = table.TryGetValue(key, out double old) ? old + mbps : mbps;
            totals?.Add(dayLocal, ReferenceEquals(table, svcs), key, row.Rx, row.Tx);
        }
        Apps = _apps.Update(apps, nowUtc);
        Services = _services.Update(svcs, nowUtc);
    }
}
