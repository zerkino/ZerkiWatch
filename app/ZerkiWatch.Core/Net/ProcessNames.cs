using System.Diagnostics;
using System.Text.RegularExpressions;

namespace ZerkiWatch.Core.Net;

/// <summary>Readable name of a process: the description of its program ("Google Chrome"), else its file name. Remembered for a while.</summary>
public sealed class ProcessNames
{
    private static readonly Regex Ended = new(@"^Process \d+$", RegexOptions.Compiled);

    private readonly object _lock = new();
    private Dictionary<int, (string Label, DateTime Until)> _cache = new();

    /// <summary>True for "Process 1234": the process had already ended when its name was asked.</summary>
    public static bool IsEnded(string label) => Ended.IsMatch(label);

    public string Label(int pid)
    {
        DateTime now = DateTime.UtcNow;
        lock (_lock)
        {
            if (_cache.TryGetValue(pid, out var c) && c.Until > now) return c.Label;
        }
        string label;
        bool found = true;
        try
        {
            using Process pr = Process.GetProcessById(pid);
            label = pr.ProcessName;
            try
            {
                string? desc = pr.MainModule?.FileVersionInfo.FileDescription;
                if (!string.IsNullOrWhiteSpace(desc)) label = desc.Trim();
            }
            catch { }
        }
        catch
        {
            label = "Process " + pid;
            found = false;
        }
        lock (_lock)
        {
            if (_cache.Count > 800) _cache = new Dictionary<int, (string, DateTime)>();
            // a name that was found is kept for a long time; "Process N" only briefly (the number may be given to another program later)
            _cache[pid] = (label, now.AddSeconds(found ? 3600 : 20));
        }
        return label;
    }
}
