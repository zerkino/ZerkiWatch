namespace ZerkiWatch.Core.History;

/// <summary>
/// Turns the measures of every second into one record per minute (port of Update-Hist and Flush-Minute of the PowerShell version):
/// speeds and loads are averaged over the seconds of the minute, bytes are added up.
/// </summary>
public sealed class MinuteAggregator
{
    /// <summary>A second that took much longer than a second (the computer was asleep) counts for 10 seconds at most.</summary>
    public const double MaxWeight = 10.0;

    private bool _open;
    private DateTime _minute;
    private double _seconds;
    private double _dl;
    private double _ul;
    private double _cpu;
    private double _ram;
    private double _gpu;
    private double _gpuSeconds;
    private double _rx;
    private double _tx;

    /// <summary>The minute that is being measured (nothing is known about it until it is over, except its bytes).</summary>
    public bool IsOpen => _open;

    public DateTime OpenMinute => _minute;

    public double PendingRx => _open ? _rx : 0;

    public double PendingTx => _open ? _tx : 0;

    /// <summary>
    /// Adds one measure. Returns the record of the previous minute when this measure belongs to the next one.
    /// </summary>
    /// <param name="seconds">Time since the previous measure.</param>
    /// <param name="gpu">Load of the graphics card, or a negative number when there is none.</param>
    public MinuteRecord? Add(DateTime nowLocal, double seconds, double dl, double ul, double cpu, double ram, double gpu, double rxBytes, double txBytes)
    {
        DateTime minute = new(nowLocal.Year, nowLocal.Month, nowLocal.Day, nowLocal.Hour, nowLocal.Minute, 0);
        MinuteRecord? done = null;
        if (_open && minute != _minute) done = Flush();
        _open = true;
        _minute = minute;
        double w = Math.Max(0, Math.Min(seconds, MaxWeight));
        _seconds += w;
        _dl += dl * w;
        _ul += ul * w;
        _cpu += cpu * w;
        _ram += ram * w;
        if (gpu >= 0)
        {
            _gpu += gpu * w;
            _gpuSeconds += w;
        }
        _rx += Math.Max(0, rxBytes);
        _tx += Math.Max(0, txBytes);
        return done;
    }

    /// <summary>Ends the minute that is open (null when there was nothing to average) and starts again from zero.</summary>
    public MinuteRecord? Flush()
    {
        MinuteRecord? record = null;
        if (_open && _seconds > 0)
        {
            record = new MinuteRecord(
                _minute,
                _dl / _seconds,
                _ul / _seconds,
                _cpu / _seconds,
                _ram / _seconds,
                _gpuSeconds > 0 ? _gpu / _gpuSeconds : -1.0,
                _rx,
                _tx);
        }
        _open = false;
        _seconds = _dl = _ul = _cpu = _ram = _gpu = _gpuSeconds = _rx = _tx = 0;
        return record;
    }
}
