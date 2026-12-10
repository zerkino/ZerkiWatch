namespace ZerkiWatch.Core.Alerts;

public enum AlertKind
{
    /// <summary>Traffic stayed above the limit for 10 seconds.</summary>
    Speed,

    /// <summary>Internet has been cut for longer than the chosen time.</summary>
    Cut,
}

public sealed record Alert(AlertKind Kind, double Mbps, string App, int Minutes);

/// <summary>
/// The two optional alerts (off by default), port of Check-Alerts of the PowerShell version. Call <see cref="Check"/> once per second.
/// Speed: download + upload at or above the limit for 10 seconds in a row, then once; it is armed again when the traffic falls under 70 % of the limit.
/// Cut: Internet cut (not by a timed cut, which comes back by itself) for longer than the chosen minutes, then once.
/// </summary>
public sealed class AlertEngine
{
    private const int SecondsAboveToAlert = 10;
    private int _speedLimit;
    private int _cutMinutes;
    private int _above;
    private bool _armed = true;
    private DateTime? _localSince;
    private bool _cutSent;

    /// <summary>Mbps (0 = off), 0 to 10000.</summary>
    public int SpeedLimitMbps
    {
        get => _speedLimit;
        set
        {
            int v = Math.Max(0, Math.Min(10000, value));
            if (v == _speedLimit) return;
            _speedLimit = v;
            _above = 0;
            _armed = true;
        }
    }

    /// <summary>Minutes (0 = off), 0 to 1440.</summary>
    public int CutMinutes
    {
        get => _cutMinutes;
        set
        {
            int v = Math.Max(0, Math.Min(1440, value));
            if (v == _cutMinutes) return;
            _cutMinutes = v;
            _cutSent = false;
        }
    }

    /// <param name="totalMbps">Download + upload now.</param>
    /// <param name="topApp">The application that uses the most (may be empty).</param>
    /// <param name="local">Internet is cut.</param>
    /// <param name="timedCut">The cut ends by itself (a "cut for 30 minutes").</param>
    /// <returns>The alerts to show now (almost always none).</returns>
    public IReadOnlyList<Alert> Check(double totalMbps, string topApp, bool local, bool timedCut, DateTime nowUtc)
    {
        List<Alert>? result = null;
        if (_speedLimit > 0)
        {
            if (totalMbps >= _speedLimit) _above++;
            else
            {
                _above = 0;
                if (totalMbps < _speedLimit * 0.7) _armed = true;
            }
            if (_above >= SecondsAboveToAlert && _armed)
            {
                _armed = false;
                (result ??= new List<Alert>()).Add(new Alert(AlertKind.Speed, totalMbps, topApp, 0));
            }
        }
        if (_cutMinutes > 0)
        {
            if (local)
            {
                _localSince ??= nowUtc;
                if (!_cutSent && !timedCut && (nowUtc - _localSince.Value).TotalMinutes >= _cutMinutes)
                {
                    _cutSent = true;
                    (result ??= new List<Alert>()).Add(new Alert(AlertKind.Cut, 0, "", _cutMinutes));
                }
            }
            else
            {
                _localSince = null;
                _cutSent = false;
            }
        }
        return result ?? (IReadOnlyList<Alert>)Array.Empty<Alert>();
    }
}
