using System.Globalization;
using ZerkiWatch.Core.Diagnostics;
using ZerkiWatch.Core.Firewall;
using ZerkiWatch.Core.Net;

namespace ZerkiWatch.Core.Modes;

/// <summary>What the firewall engine does (the real one, or a fake one for the demo and the tests).</summary>
public interface IFirewall
{
    NetMode GetMode();

    void SetLocal();

    void SetInternet();
}

/// <summary>The real Windows Firewall.</summary>
public sealed class WindowsFirewall : IFirewall
{
    private readonly FirewallEngine _engine = new();

    public NetMode GetMode() => _engine.GetMode();

    public void SetLocal() => _engine.SetLocal();

    public void SetInternet() => _engine.SetInternet();
}

/// <summary>Remembers the mode in memory only: for the demo (nothing is cut) and for tests.</summary>
public sealed class FakeFirewall : IFirewall
{
    public NetMode Mode { get; set; } = NetMode.Internet;

    public int Delay { get; set; } = 150;

    public Exception? FailWith { get; set; }

    public NetMode GetMode() => Mode;

    public void SetLocal()
    {
        Thread.Sleep(Delay);
        if (FailWith != null) throw FailWith;
        Mode = NetMode.Local;
    }

    public void SetInternet()
    {
        Thread.Sleep(Delay);
        if (FailWith != null) throw FailWith;
        Mode = NetMode.Internet;
    }
}

/// <summary>Results of the two network tests: is Internet reachable, does the router answer.</summary>
public sealed record NetTests(bool Internet, bool Box);

public enum TimedCutKind { Cancel, Minutes15, Minutes30, Minutes60, TomorrowAt7 }

/// <summary>How a quick change of the big switch ended (see <see cref="ModeController.SwitchAsync"/>).</summary>
public enum SwitchOutcome { Done, Busy, Failed }

/// <summary>
/// The state of the big switch: Internet on or cut, a change in progress, the result of the last tests, the automatic return time.
/// Port of Start-NetJob, Update-Ui, Start-TimedCut and Check-TimedCut of the PowerShell version (same files: mode.txt and cut-until.txt).
/// Events are raised on a worker thread: the screen has to hand them over to its own thread.
/// </summary>
public sealed class ModeController
{
    private readonly IFirewall _firewall;
    private readonly string _dir;
    private readonly Func<Task<NetTests>> _tests;
    private readonly Func<DateTime> _now;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public ModeController(IFirewall firewall, string configDir, Func<Task<NetTests>>? tests = null, Func<DateTime>? utcNow = null)
    {
        _firewall = firewall;
        _dir = configDir;
        _tests = tests ?? RunRealTests;
        _now = utcNow ?? (() => DateTime.UtcNow);
    }

    public NetMode Mode { get; private set; } = NetMode.Internet;

    /// <summary>A change or a test is running.</summary>
    public bool Busy { get; private set; }

    /// <summary>True while the firewall is being changed (the screen shows "please wait" and a turning ring).</summary>
    public bool Switching { get; private set; }

    public NetTests? Tests { get; private set; }

    /// <summary>The last error (null when none): a key of lang\*.txt with its values, or a plain text.</summary>
    public string? ErrorKey { get; private set; }

    public object?[] ErrorArgs { get; private set; } = Array.Empty<object?>();

    public string? ErrorText { get; private set; }

    /// <summary>When Internet comes back by itself (UTC), or null.</summary>
    public DateTime? CutUntilUtc { get; private set; }

    public event EventHandler? Changed;

    /// <summary>A timed cut has just been started (argument: the time Internet comes back, UTC).</summary>
    public event EventHandler<DateTime>? TimedCutStarted;

    public event EventHandler? TimedCutEnded;

    private string ModeFile => Path.Combine(_dir, "mode.txt");

    private string CutFile => Path.Combine(_dir, "cut-until.txt");

    private void Raise() => Changed?.Invoke(this, EventArgs.Empty);

    /// <summary>Last known mode and automatic return time, read from two tiny files (instant); the real state is read by <see cref="RefreshAsync"/>.</summary>
    public void LoadCached()
    {
        try
        {
            if (File.Exists(ModeFile))
            {
                string m = (File.ReadLines(ModeFile).FirstOrDefault() ?? "").Trim().ToUpperInvariant();
                if (m == "LOCAL") Mode = NetMode.Local;
                else if (m == "INTERNET") Mode = NetMode.Internet;
            }
        }
        catch { }
        try
        {
            if (File.Exists(CutFile))
            {
                string v = (File.ReadLines(CutFile).FirstOrDefault() ?? "").Trim();
                CutUntilUtc = DateTime.Parse(v, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime();
            }
        }
        catch { CutUntilUtc = null; }
    }

    private void SaveMode()
    {
        try
        {
            Directory.CreateDirectory(_dir);
            File.WriteAllText(ModeFile, Mode == NetMode.Local ? "LOCAL" : "INTERNET", System.Text.Encoding.ASCII);
        }
        catch { }
    }

    private void SaveCut()
    {
        try
        {
            Directory.CreateDirectory(_dir);
            if (CutUntilUtc == null) { if (File.Exists(CutFile)) File.Delete(CutFile); }
            else File.WriteAllText(CutFile, CutUntilUtc.Value.ToString("o", CultureInfo.InvariantCulture), System.Text.Encoding.ASCII);
        }
        catch { }
    }

    private static async Task<NetTests> RunRealTests()
    {
        Task<bool> net = NetProbe.TestInternetAsync();
        Task<bool> box = NetProbe.TestBoxAsync();
        await Task.WhenAll(net, box).ConfigureAwait(false);
        return new NetTests(net.Result, box.Result);
    }

    private void SetError(Exception ex)
    {
        if (ex is FirewallException fe) { ErrorKey = fe.Key; ErrorArgs = fe.Args; ErrorText = null; }
        else { ErrorKey = null; ErrorArgs = Array.Empty<object?>(); ErrorText = ex.Message; }
    }

    private void ClearError()
    {
        ErrorKey = null;
        ErrorArgs = Array.Empty<object?>();
        ErrorText = null;
    }

    /// <summary>Reads the real state of the firewall (for example after a change made by the iPhone or by the other version).</summary>
    public async Task RefreshAsync()
    {
        if (Busy) return;
        NetMode real;
        try { real = await Task.Run(_firewall.GetMode).ConfigureAwait(false); }
        catch (Exception ex) { AppLog.Error("read firewall mode", ex); return; }
        if (Busy) return;
        if (real != Mode)
        {
            Mode = real;
            SaveMode();
            if (real == NetMode.Internet && CutUntilUtc != null) { CutUntilUtc = null; SaveCut(); }
            Raise();
        }
    }

    public Task ToggleAsync() => SetAsync(Mode == NetMode.Local ? NetMode.Internet : NetMode.Local);

    /// <summary>Cuts or restores Internet, then runs the two tests. Does nothing when a change is already running.</summary>
    public Task SetAsync(NetMode target) => SetCoreAsync(target, null);

    /// <summary>
    /// Like <see cref="SetAsync"/>, but the answer comes as soon as the firewall is changed (the two tests go on by themselves afterwards):
    /// the iPhone wants its answer quickly. <see cref="SwitchOutcome.Busy"/> when another change or test is running.
    /// </summary>
    public async Task<SwitchOutcome> SwitchAsync(NetMode target)
    {
        var switched = new TaskCompletionSource<SwitchOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task running = SetCoreAsync(target, switched);
        SwitchOutcome outcome = await switched.Task.ConfigureAwait(false);
        // what remains (the tests) is not waited for, but a failure must not go unnoticed
        _ = running.ContinueWith(t => AppLog.Error("switch tests", t.Exception), TaskContinuationOptions.OnlyOnFaulted);
        return outcome;
    }

    private async Task SetCoreAsync(NetMode target, TaskCompletionSource<SwitchOutcome>? switched)
    {
        if (!await _gate.WaitAsync(0).ConfigureAwait(false))
        {
            switched?.TrySetResult(SwitchOutcome.Busy);
            return;
        }
        try
        {
            Busy = true;
            Switching = true;
            Tests = null;
            ClearError();
            Raise();
            bool ok = await SwitchCoreAsync(target).ConfigureAwait(false);
            Switching = false;
            switched?.TrySetResult(ok ? SwitchOutcome.Done : SwitchOutcome.Failed);
            if (ok) await RunTestsCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            Switching = false;
            Busy = false;
            _gate.Release();
            Raise();
            switched?.TrySetResult(SwitchOutcome.Failed);
        }
    }

    private async Task<bool> SwitchCoreAsync(NetMode target)
    {
        NetMode before = Mode;
        try
        {
            await Task.Run(() => { if (target == NetMode.Local) _firewall.SetLocal(); else _firewall.SetInternet(); }).ConfigureAwait(false);
            Mode = target;
            SaveMode();
            if (target == NetMode.Internet && CutUntilUtc != null) { CutUntilUtc = null; SaveCut(); }
            AppLog.Info("mode " + target);
            return true;
        }
        catch (Exception ex)
        {
            SetError(ex);
            AppLog.Error("switch to " + target, ex);
            try { Mode = await Task.Run(_firewall.GetMode).ConfigureAwait(false); } catch { Mode = before; }
            return false;
        }
    }

    private async Task RunTestsCoreAsync()
    {
        try { Tests = await _tests().ConfigureAwait(false); }
        catch (Exception ex) { AppLog.Error("network tests", ex); Tests = new NetTests(false, false); }
    }

    /// <summary>The two tests only ("Retest" button).</summary>
    public async Task RetestAsync()
    {
        if (!await _gate.WaitAsync(0).ConfigureAwait(false)) return;
        try
        {
            Busy = true;
            Tests = null;
            ClearError();
            Raise();
            await RunTestsCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            Busy = false;
            _gate.Release();
            Raise();
        }
    }

    /// <summary>
    /// Cuts Internet (when it is not cut yet) and remembers when it comes back. Returns false when a change is already running.
    /// With <paramref name="quick"/> the answer does not wait for the two tests (the iPhone).
    /// </summary>
    public async Task<bool> StartTimedCutAsync(TimedCutKind kind, bool quick = false)
    {
        if (kind == TimedCutKind.Cancel)
        {
            CutUntilUtc = null;
            SaveCut();
            Raise();
            return true;
        }
        if (Busy) return false;
        DateTime until = kind switch
        {
            TimedCutKind.Minutes15 => _now().AddMinutes(15),
            TimedCutKind.Minutes30 => _now().AddMinutes(30),
            TimedCutKind.Minutes60 => _now().AddMinutes(60),
            _ => DateTime.Today.AddDays(1).AddHours(7).ToUniversalTime(),
        };
        if (Mode != NetMode.Local)
        {
            if (quick)
            {
                if (await SwitchAsync(NetMode.Local).ConfigureAwait(false) != SwitchOutcome.Done) return false;
            }
            else
            {
                await SetAsync(NetMode.Local).ConfigureAwait(false);
            }
            if (Mode != NetMode.Local) return false;
        }
        CutUntilUtc = until;
        SaveCut();
        Raise();
        TimedCutStarted?.Invoke(this, until);
        return true;
    }

    /// <summary>Called every second: brings Internet back when the time has come, forgets the timer when the user already restored Internet.</summary>
    public async Task TickAsync()
    {
        if (CutUntilUtc == null || Busy) return;
        if (Mode != NetMode.Local)
        {
            CutUntilUtc = null;
            SaveCut();
            Raise();
            return;
        }
        if (_now() >= CutUntilUtc.Value)
        {
            CutUntilUtc = null;
            SaveCut();
            await SetAsync(NetMode.Internet).ConfigureAwait(false);
            TimedCutEnded?.Invoke(this, EventArgs.Empty);
        }
    }
}
