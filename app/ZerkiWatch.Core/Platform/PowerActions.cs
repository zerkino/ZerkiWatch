using System.Diagnostics;
using System.Runtime.InteropServices;
using ZerkiWatch.Core.Diagnostics;

namespace ZerkiWatch.Core.Platform;

/// <summary>What the iPhone can ask the PC to do with its power: lock, turn the screen off, sleep, restart, shut down. Every method returns null when it worked, or the reason when it did not.</summary>
public interface IPowerActions
{
    string? Lock();

    string? ScreenOff();

    /// <summary>Puts the PC to sleep (the call returns when the PC wakes up, or at once when it refuses).</summary>
    string? Sleep();

    /// <summary>Restarts or shuts down after <paramref name="seconds"/> seconds, with a reason that Windows shows to the person at the PC.</summary>
    string? Shutdown(bool restart, int seconds, string reason);

    /// <summary>Cancels a restart or a shutdown that was announced. Nothing to cancel is not an error.</summary>
    string? CancelShutdown();
}

/// <summary>The real thing (port of Invoke-Power).</summary>
public sealed class WindowsPowerActions : IPowerActions
{
    private const uint WM_SYSCOMMAND = 0x0112;
    private const int SC_MONITORPOWER = 0xF170;
    private const uint SMTO_ABORTIFHUNG = 0x0002;
    private static readonly IntPtr HWND_BROADCAST = new(0xFFFF);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool LockWorkStation();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);

    public string? Lock()
    {
        try
        {
            return LockWorkStation() ? null : "LockWorkStation " + Marshal.GetLastWin32Error();
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    public string? ScreenOff()
    {
        try
        {
            // 2 = turn the monitors off; "abort if hung" so that a frozen window cannot hold the call
            SendMessageTimeout(HWND_BROADCAST, WM_SYSCOMMAND, new IntPtr(SC_MONITORPOWER), new IntPtr(2), SMTO_ABORTIFHUNG, 1000, out _);
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    public string? Sleep()
    {
        try
        {
            return SetSuspendState(false, false, false) ? null : "SetSuspendState " + Marshal.GetLastWin32Error();
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    public string? Shutdown(bool restart, int seconds, string reason)
    {
        string text = reason.Replace("\"", "'");
        return RunShutdown((restart ? "/r" : "/s") + " /t " + Math.Max(0, seconds) + " /c \"" + text + "\"", okCode1116: false);
    }

    public string? CancelShutdown() => RunShutdown("/a", okCode1116: true);

    /// <summary>Runs shutdown.exe. Code 1116 means "no shutdown was announced", which is fine when cancelling.</summary>
    private static string? RunShutdown(string arguments, bool okCode1116)
    {
        try
        {
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "shutdown.exe");
            using Process? p = Process.Start(new ProcessStartInfo(exe, arguments) { CreateNoWindow = true, UseShellExecute = false });
            if (p == null) return "shutdown.exe";
            if (!p.WaitForExit(15000)) return "shutdown.exe timeout";
            if (p.ExitCode == 0 || (okCode1116 && p.ExitCode == 1116)) return null;
            return "shutdown code " + p.ExitCode;
        }
        catch (Exception ex)
        {
            AppLog.Error("shutdown.exe", ex);
            return ex.Message;
        }
    }
}

/// <summary>Does nothing but remember what was asked (the demo and the tests).</summary>
public sealed class FakePowerActions : IPowerActions
{
    private readonly List<string> _calls = new();

    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (_calls) return _calls.ToArray();
        }
    }

    public string? FailWith { get; set; }

    private string? Record(string what)
    {
        lock (_calls) _calls.Add(what);
        return FailWith;
    }

    public string? Lock() => Record("lock");

    public string? ScreenOff() => Record("screen");

    public string? Sleep() => Record("sleep");

    public string? Shutdown(bool restart, int seconds, string reason) => Record((restart ? "restart " : "shutdown ") + seconds);

    public string? CancelShutdown() => Record("cancel");
}
