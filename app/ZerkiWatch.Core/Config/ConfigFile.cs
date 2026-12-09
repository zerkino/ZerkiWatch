using System.Text;

namespace ZerkiWatch.Core.Config;

/// <summary>
/// %APPDATA%\ZerkiWatch\config.txt: lines "Key=Value", the same file as the PowerShell version (language, theme, bar, alerts, disks...).
/// Keys that this version does not know are kept when the file is written.
/// </summary>
public sealed class ConfigFile
{
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);
    private readonly List<string> _order = new();

    public string Path { get; }

    public ConfigFile(string path)
    {
        Path = path;
    }

    public static ConfigFile Load(string path)
    {
        var c = new ConfigFile(path);
        try
        {
            if (File.Exists(path)) c.Parse(File.ReadAllText(path, Encoding.UTF8));
        }
        catch { }
        return c;
    }

    public void Parse(string text)
    {
        foreach (string line in text.Split('\n'))
        {
            string ln = line.Trim('\r', ' ', '\t');
            int i = ln.IndexOf('=');
            if (i < 1) continue;
            Set(ln.Substring(0, i).Trim(), ln.Substring(i + 1).Trim());
        }
    }

    public bool Has(string key) => _values.ContainsKey(key);

    public int Count => _values.Count;

    public string Get(string key, string fallback = "") => _values.TryGetValue(key, out string? v) ? v : fallback;

    public bool GetBool(string key, bool fallback) => _values.TryGetValue(key, out string? v) ? v == "1" : fallback;

    public int GetInt(string key, int fallback, int min = int.MinValue, int max = int.MaxValue)
    {
        if (_values.TryGetValue(key, out string? v) && int.TryParse(v, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int n))
            return Math.Max(min, Math.Min(max, n));
        return fallback;
    }

    public void Set(string key, string value)
    {
        if (!_values.ContainsKey(key)) _order.Add(key);
        _values[key] = value;
    }

    public void SetBool(string key, bool value) => Set(key, value ? "1" : "0");

    public void Remove(string key)
    {
        if (_values.Remove(key)) _order.Remove(key);
    }

    public string ToText() => string.Join("\r\n", _order.Select(k => k + "=" + _values[k])) + (_order.Count > 0 ? "\r\n" : "");

    /// <summary>Writes the file (never throws; returns false when it could not be written).</summary>
    public bool Save()
    {
        try
        {
            string? dir = System.IO.Path.GetDirectoryName(Path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(Path, ToText(), new UTF8Encoding(false));
            return true;
        }
        catch { return false; }
    }
}
