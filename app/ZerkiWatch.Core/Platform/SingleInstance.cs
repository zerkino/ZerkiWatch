namespace ZerkiWatch.Core.Platform;

/// <summary>
/// One ZerkiWatch at a time: the second one wakes the first one up (its window comes back) and ends. Uses a named mutex and a named event of the
/// current Windows session, like the PowerShell version does (under other names: both versions can be told apart).
/// </summary>
public sealed class SingleInstance : IDisposable
{
    /// <summary>The names used by the PowerShell version (ZerkiWatch.bat): when this mutex exists, the old version is running.</summary>
    public const string OldScriptMutex = @"Local\ZerkiWatchApp";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _show;
    private readonly ManualResetEventSlim _stop = new(false);
    private Thread? _listener;

    public SingleInstance(string name = "ZerkiWatchApp8")
    {
        _mutex = new Mutex(false, @"Local\" + name, out bool createdNew);
        _show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + name + "Show");
        IsFirst = createdNew;
    }

    /// <summary>True when no other ZerkiWatch of this kind was running.</summary>
    public bool IsFirst { get; }

    /// <summary>Asks the running one to show its window.</summary>
    public void SignalFirst()
    {
        try { _show.Set(); } catch { }
    }

    /// <summary>Calls <paramref name="onShow"/> (on another thread) every time a second start asks for the window.</summary>
    public void ListenForShow(Action onShow)
    {
        if (_listener != null) return;
        EventWaitHandle show = _show;
        _listener = new Thread(() =>
        {
            var handles = new WaitHandle[] { show, _stop.WaitHandle };
            while (WaitHandle.WaitAny(handles) == 0)
            {
                try { onShow(); } catch { }
            }
        })
        { IsBackground = true, Name = "ZerkiWatch show listener" };
        _listener.Start();
    }

    /// <summary>True when the PowerShell version of ZerkiWatch (ZerkiWatch.bat) is running.</summary>
    public static bool OldScriptRunning()
    {
        try
        {
            if (Mutex.TryOpenExisting(OldScriptMutex, out Mutex? m))
            {
                m.Dispose();
                return true;
            }
        }
        catch
        {
            // not readable: assume nothing is running
        }
        return false;
    }

    public void Dispose()
    {
        _stop.Set();
        try { _listener?.Join(1000); } catch { }
        try { _show.Dispose(); } catch { }
        try { _mutex.Dispose(); } catch { }
    }
}
