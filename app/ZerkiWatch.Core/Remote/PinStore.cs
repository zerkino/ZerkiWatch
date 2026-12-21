using System.Security.Cryptography;
using System.Text;
using ZerkiWatch.Core.Diagnostics;

namespace ZerkiWatch.Core.Remote;

/// <summary>
/// The code (PIN) that the iPhone sends with every request. It lives in password.txt, the file of the PowerShell version, so the code
/// that is on the iPhone already keeps working: six digits are chosen the first time, and the person can choose another one (4 to 64 characters).
/// </summary>
public sealed class PinStore
{
    public const int MinLength = 4;
    public const int MaxLength = 64;

    private readonly object _lock = new();
    private string? _cached;

    public PinStore(string directory)
    {
        FilePath = Path.Combine(directory, "password.txt");
    }

    public string FilePath { get; }

    /// <summary>Six digits, drawn with the random generator of Windows.</summary>
    public static string NewPin() => RandomNumberGenerator.GetInt32(100000, 1000000).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// True for a code that can travel in a header of a web request: 4 to 64 characters, letters, digits and signs of the keyboard (no space, no accent).
    /// The code of the PowerShell version is kept whatever it is, but a new one has to follow this rule.
    /// </summary>
    public static bool IsValid(string? value)
    {
        if (value == null || value.Length < MinLength || value.Length > MaxLength) return false;
        foreach (char c in value)
        {
            if (c < '!' || c > '~') return false;
        }
        return true;
    }

    /// <summary>The code; chosen and written down when there is none yet.</summary>
    public string Get()
    {
        lock (_lock)
        {
            if (_cached != null) return _cached;
            try
            {
                if (File.Exists(FilePath))
                {
                    string v = (File.ReadLines(FilePath).FirstOrDefault() ?? "").Trim();
                    if (v.Length > 0) return _cached = v;
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("pin read", ex);
            }
            string created = NewPin();
            Write(created);
            return _cached = created;
        }
    }

    /// <summary>Keeps a new code. False (nothing changes) when it is not valid or cannot be written.</summary>
    public bool Set(string? value)
    {
        string v = (value ?? "").Trim();
        if (!IsValid(v)) return false;
        lock (_lock)
        {
            if (!Write(v)) return false;
            _cached = v;
            return true;
        }
    }

    /// <summary>Chooses another six-digit code.</summary>
    public string Regenerate()
    {
        string pin = NewPin();
        Set(pin);
        return Get();
    }

    /// <summary>True when <paramref name="given"/> is the code. The comparison takes the same time whatever the first wrong character is.</summary>
    public bool Matches(string? given)
    {
        if (string.IsNullOrEmpty(given)) return false;
        byte[] a = Encoding.UTF8.GetBytes(given);
        byte[] b = Encoding.UTF8.GetBytes(Get());
        return CryptographicOperations.FixedTimeEquals(a, b);
    }

    private bool Write(string pin)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, pin + "\r\n", Encoding.ASCII);
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Error("pin write", ex);
            return false;
        }
    }
}

public enum PinVerdict
{
    /// <summary>The code is right.</summary>
    Ok,

    /// <summary>The code is wrong.</summary>
    Wrong,

    /// <summary>Too many wrong codes: nothing is looked at until the waiting time is over.</summary>
    Locked,
}

/// <summary>
/// Stops somebody from trying every code: five wrong ones in a row lock that device (its address) for one minute, then two, four... up to a quarter of an hour.
/// The other devices of the house are not locked out (in the PowerShell version one device could lock the owner out).
/// </summary>
public sealed class PinGate
{
    private sealed class Entry
    {
        public int Fails;
        public int Lockouts;
        public DateTime LockedUntil;
        public DateTime LastSeen;
    }

    private readonly object _lock = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly Func<DateTime> _now;
    private readonly int _maxFails;
    private readonly int _lockSeconds;

    public PinGate(Func<DateTime>? utcNow = null, int maxFails = 5, int lockSeconds = 60)
    {
        _now = utcNow ?? (() => DateTime.UtcNow);
        _maxFails = Math.Max(1, maxFails);
        _lockSeconds = Math.Max(1, lockSeconds);
    }

    /// <summary>Looks at one try. <paramref name="isRight"/> is only called when the device is not locked.</summary>
    public PinVerdict Attempt(string client, Func<bool> isRight)
    {
        lock (_lock)
        {
            DateTime now = _now();
            Forget(now);
            if (!_entries.TryGetValue(client, out Entry? e))
            {
                e = new Entry();
                _entries[client] = e;
            }
            e.LastSeen = now;
            if (e.LockedUntil > now) return PinVerdict.Locked;
            if (isRight())
            {
                e.Fails = 0;
                e.Lockouts = 0;
                return PinVerdict.Ok;
            }
            e.Fails++;
            if (e.Fails >= _maxFails)
            {
                e.Fails = 0;
                double seconds = Math.Min(900, _lockSeconds * Math.Pow(2, Math.Min(e.Lockouts, 10)));
                e.Lockouts++;
                e.LockedUntil = now.AddSeconds(seconds);
            }
            return PinVerdict.Wrong;
        }
    }

    /// <summary>Seconds that this device still has to wait (0 when it is not locked).</summary>
    public int WaitSeconds(string client)
    {
        lock (_lock)
        {
            if (!_entries.TryGetValue(client, out Entry? e)) return 0;
            double left = (e.LockedUntil - _now()).TotalSeconds;
            return left > 0 ? (int)Math.Ceiling(left) : 0;
        }
    }

    /// <summary>Devices that have not been seen for an hour are forgotten (the table cannot grow for ever).</summary>
    private void Forget(DateTime now)
    {
        if (_entries.Count < 64) return;
        var old = new List<string>();
        foreach (KeyValuePair<string, Entry> kv in _entries)
        {
            if ((now - kv.Value.LastSeen).TotalHours >= 1 && kv.Value.LockedUntil <= now) old.Add(kv.Key);
        }
        foreach (string key in old) _entries.Remove(key);
    }
}
