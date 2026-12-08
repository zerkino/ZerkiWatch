using System.Diagnostics;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;
using ZerkiWatch.Core.Diagnostics;

namespace ZerkiWatch.Core.Net;

/// <summary>Bytes received and sent by one process since the previous <see cref="EtwMonitor.Take"/>.</summary>
public readonly record struct PidBytes(int Pid, long Rx, long Tx);

/// <summary>What happened since the previous <see cref="EtwMonitor.Take"/>: <see cref="Seconds"/> is the length of that period.</summary>
public sealed record EtwSnapshot(double Seconds, IReadOnlyList<PidBytes> Rows);

/// <summary>
/// Real-time network trace: every packet of every process is counted as it happens (the PowerShell version captured windows of 3 to 6 seconds,
/// with small gaps in between). Needs administrator rights.
/// </summary>
public sealed class EtwMonitor : IDisposable
{
    public static readonly Guid KernelNetworkProvider = new("7dd42a49-5329-4832-8dfd-43d979153a88");

    private readonly string _sessionName;
    private readonly object _lock = new();
    private Dictionary<int, long[]> _acc = new();
    private long _lastTake = Stopwatch.GetTimestamp();
    private Thread? _thread;
    private TraceEventSession? _session;
    private volatile bool _run;
    private long _events;

    public EtwMonitor(string sessionName = "ZerkiWatchNetLive")
    {
        _sessionName = sessionName;
    }

    /// <summary>"starting", "ok" or the reason why the trace could not start.</summary>
    public volatile string Status = "starting";

    /// <summary>When set, the name of a process is looked up the first time it shows up (a short-lived program can be named before it ends).</summary>
    public ProcessNames? Names { get; set; }

    /// <summary>When true (default) a packet from this PC to itself is not counted, like in the PowerShell version.</summary>
    public bool IgnoreSelfTraffic { get; set; } = true;

    public long EventCount => Interlocked.Read(ref _events);

    public void Start()
    {
        if (_thread != null) return;
        _run = true;
        _thread = new Thread(Loop) { IsBackground = true, Name = "ZerkiWatch network trace" };
        _thread.Start();
    }

    public void Stop()
    {
        _run = false;
        try { _session?.Stop(); } catch { }
        Thread? t = _thread;
        _thread = null;
        try { t?.Join(5000); } catch { }
    }

    public void Dispose() => Stop();

    private void Loop()
    {
        while (_run)
        {
            try
            {
                using var session = new TraceEventSession(_sessionName);
                _session = session;
                session.EnableProvider(KernelNetworkProvider, TraceEventLevel.Verbose, 0x30);   // 0x10 = IPv4, 0x20 = IPv6
                session.Source.AllEvents += OnEvent;
                Status = "ok";
                AppLog.Info("network trace started");
                session.Source.Process();   // returns when the session is stopped
                Status = _run ? "stopped" : "stopped (normal)";
            }
            catch (Exception ex)
            {
                Status = "trace failed: " + ex.Message;
                AppLog.Error("network trace", ex);
            }
            finally
            {
                _session = null;
            }
            for (int i = 0; _run && i < 60; i++) Thread.Sleep(100);   // wait 6 s before trying again
        }
    }

    private void OnEvent(TraceEvent data)
    {
        if (!EtwPayload.TryParse((int)data.ID, data.EventData(), out EtwPacket p)) return;
        if (IgnoreSelfTraffic && p.SelfTraffic) return;
        AddPacket(p);
    }

    internal void AddPacket(EtwPacket p)
    {
        Interlocked.Increment(ref _events);
        bool isNew = false;
        lock (_lock)
        {
            if (!_acc.TryGetValue(p.Pid, out long[]? a)) { a = new long[2]; _acc[p.Pid] = a; isNew = true; }
            if (p.IsReceive) a[0] += p.Size; else a[1] += p.Size;
        }
        ProcessNames? names = Names;
        if (isNew && names != null)
        {
            int pid = p.Pid;
            ThreadPool.QueueUserWorkItem(_ => names.Label(pid));
        }
    }

    /// <summary>The bytes counted since the previous call, per process.</summary>
    public EtwSnapshot Take()
    {
        Dictionary<int, long[]> acc;
        long now = Stopwatch.GetTimestamp();
        lock (_lock)
        {
            acc = _acc;
            _acc = new Dictionary<int, long[]>();
        }
        double secs = Math.Max(0.05, Stopwatch.GetElapsedTime(_lastTake, now).TotalSeconds);
        _lastTake = now;
        var rows = acc.Select(kv => new PidBytes(kv.Key, kv.Value[0], kv.Value[1])).ToList();
        return new EtwSnapshot(secs, rows);
    }
}
