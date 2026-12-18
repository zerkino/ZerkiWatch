using ZerkiWatch.Core.Monitoring;

namespace ZerkiWatch.Core.History;

/// <summary>
/// Feeds the history with the measure of every second (port of Update-Hist of the PowerShell version): the seconds are averaged into
/// minutes, every finished minute is written to history.csv, and the bytes are added to the total of the day.
/// It runs on the thread of the measures, so it keeps recording while every window is hidden.
/// </summary>
public sealed class HistoryRecorder
{
    private readonly object _lock = new();
    private readonly HistoryStore _store;
    private readonly MinuteAggregator _minute = new();
    private bool _started;
    private bool _closed;
    private DateTime _lastUtc;
    private double _lastRx;
    private double _lastTx;

    public HistoryRecorder(HistoryStore store)
    {
        _store = store;
    }

    /// <summary>Number of minutes written since the start.</summary>
    public int Written { get; private set; }

    /// <param name="snapshot">The measure of this second.</param>
    /// <param name="nowLocal">The time of the PC (the minute and the day of the record).</param>
    public void Record(MonitorSnapshot snapshot, DateTime nowLocal)
    {
        lock (_lock)
        {
            if (_closed) return;
            double seconds = 1.0;
            double rx = 0;
            double tx = 0;
            if (_started)
            {
                seconds = (snapshot.TimeUtc - _lastUtc).TotalSeconds;
                rx = Math.Max(0, snapshot.TotalRxBytes - _lastRx);
                tx = Math.Max(0, snapshot.TotalTxBytes - _lastTx);
            }
            _started = true;
            _lastUtc = snapshot.TimeUtc;
            _lastRx = snapshot.TotalRxBytes;
            _lastTx = snapshot.TotalTxBytes;

            double gpu = snapshot.Hardware.GpuAvailable ? snapshot.Hardware.GpuPercent : -1.0;
            MinuteRecord? done = _minute.Add(nowLocal, seconds, snapshot.DlMbps, snapshot.UlMbps, snapshot.CpuPercent, snapshot.RamPercent, gpu, rx, tx);
            if (done != null)
            {
                _store.Append(done.Value);
                Written++;
            }
            _store.SetPending(_minute.OpenMinute, _minute.PendingRx, _minute.PendingTx);
            _store.SaveDaysIfDue(snapshot.TimeUtc);
        }
    }

    /// <summary>The program ends: the minute that is going on is written too (it is short, but it counts), and so are the totals of the days.</summary>
    public void Close()
    {
        lock (_lock)
        {
            if (_closed) return;
            _closed = true;
            MinuteRecord? last = _minute.Flush();
            if (last != null)
            {
                _store.Append(last.Value);
                Written++;
            }
            _store.SetPending(default, 0, 0);
            _store.SaveDays();
        }
    }
}
