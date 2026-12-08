namespace ZerkiWatch.Core.Apps;

/// <summary>One line of the application (or service) list: name and rate in Mbps (0 = quiet, shown "--").</summary>
public sealed record AppRow(string Name, double Mbps);

/// <summary>
/// Keeps the list of applications (or services) that moved at least one byte, busiest first.
/// One that went quiet stays in the list with a rate of 0 for <see cref="HoldSeconds"/>, so that a short exchange can be read
/// before its row goes away (port of Convert-Rows of the PowerShell version).
/// </summary>
public sealed class RowTracker
{
    private readonly Dictionary<string, DateTime> _seen = new(StringComparer.Ordinal);

    public double HoldSeconds { get; set; } = 15;

    public int MaxRows { get; set; } = 60;

    public int Tracked => _seen.Count;

    /// <param name="current">Rate in Mbps of each name that moved a byte since the last call.</param>
    /// <param name="nowUtc">Current time (UTC).</param>
    public IReadOnlyList<AppRow> Update(IReadOnlyDictionary<string, double> current, DateTime nowUtc)
    {
        foreach (string name in current.Keys) _seen[name] = nowUtc;
        var items = new List<(string Name, double Mbps, double Age)>();
        var gone = new List<string>();
        foreach (KeyValuePair<string, DateTime> kv in _seen)
        {
            double age = (nowUtc - kv.Value).TotalSeconds;
            if (age > HoldSeconds) { gone.Add(kv.Key); continue; }
            double m = current.TryGetValue(kv.Key, out double v) ? v : 0.0;
            items.Add((kv.Key, m, age));
        }
        foreach (string g in gone) _seen.Remove(g);
        return items
            .OrderByDescending(i => i.Mbps)
            .ThenBy(i => i.Age)
            .Take(MaxRows)
            .Select(i => new AppRow(i.Name, Math.Round(i.Mbps, 6)))
            .ToList();
    }

    public void Clear() => _seen.Clear();
}
