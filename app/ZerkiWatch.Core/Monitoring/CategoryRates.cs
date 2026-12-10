using System.Diagnostics;

namespace ZerkiWatch.Core.Monitoring;

/// <summary>
/// Reads some counters of a Windows performance category for all its instances at once (one read of the whole category per call, instead of
/// one read per counter and per instance: the "GPU Engine" category can have several hundred instances). The value of a counter is computed
/// from the previous call, like PerformanceCounter.NextValue() does, so the first call only fills the memory and returns no value (NaN).
/// </summary>
internal sealed class CategoryRates
{
    private readonly PerformanceCounterCategory _category;
    private readonly string[] _counters;
    private readonly bool[] _raw;
    private readonly Dictionary<string, CounterSample>[] _previous;

    /// <param name="counters">Counter names (English names work on every Windows language); Raw = the counter is a plain number (bytes in use) and not a rate.</param>
    public CategoryRates(string category, params (string Counter, bool Raw)[] counters)
    {
        _category = new PerformanceCounterCategory(category);
        _counters = counters.Select(c => c.Counter).ToArray();
        _raw = counters.Select(c => c.Raw).ToArray();
        _previous = counters.Select(_ => new Dictionary<string, CounterSample>(StringComparer.OrdinalIgnoreCase)).ToArray();
    }

    /// <summary>The values of every instance (one number per counter, in the order of the constructor; NaN = not known yet), or null when the category cannot be read here.</summary>
    public Dictionary<string, double[]>? Read()
    {
        InstanceDataCollectionCollection all;
        try { all = _category.ReadCategory(); }
        catch { return null; }

        var result = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < _counters.Length; i++)
        {
            var next = new Dictionary<string, CounterSample>(StringComparer.OrdinalIgnoreCase);
            if (all.Contains(_counters[i]))
            {
                foreach (object? item in all[_counters[i]].Values)
                {
                    if (item is not InstanceData d) continue;
                    CounterSample current = d.Sample;
                    next[d.InstanceName] = current;
                    double value = double.NaN;
                    if (_raw[i]) value = current.RawValue;
                    else if (_previous[i].TryGetValue(d.InstanceName, out CounterSample old))
                    {
                        try { value = CounterSample.Calculate(old, current); } catch { value = double.NaN; }
                    }
                    if (!result.TryGetValue(d.InstanceName, out double[]? row))
                    {
                        row = new double[_counters.Length];
                        Array.Fill(row, double.NaN);
                        result[d.InstanceName] = row;
                    }
                    row[i] = value;
                }
            }
            _previous[i] = next;
        }
        return result;
    }
}
