using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;
using ZerkiWatch.Core.Diagnostics;

namespace ZerkiWatch.Core.Platform;

/// <summary>
/// Start with Windows: a scheduled task that runs ZerkiWatch at logon with the highest rights (so there is no administrator prompt at each start).
/// Same task name as the PowerShell version ("ZerkiWatch"; the older "ModeReseau" is removed), so turning it on from one version replaces the other's.
/// </summary>
public static class Autostart
{
    public const string TaskName = "ZerkiWatch";
    private const string OldTaskName = "ModeReseau";

    private static string TaskFile(string name) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "Tasks", name);

    /// <summary>True when the task exists (file test: instant, no program started).</summary>
    public static bool IsEnabled(string name = TaskName)
    {
        try { return File.Exists(TaskFile(name)) || (name == TaskName && File.Exists(TaskFile(OldTaskName))); }
        catch { return false; }
    }

    /// <summary>The task as XML (Task Scheduler 1.2 format).</summary>
    public static string BuildXml(string exePath, string arguments, string user)
    {
        string E(string s) => SecurityElement.Escape(s) ?? "";
        string dir = Path.GetDirectoryName(exePath) ?? "";
        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-16\"?>");
        sb.AppendLine("<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">");
        sb.AppendLine("  <RegistrationInfo><Description>ZerkiWatch</Description></RegistrationInfo>");
        sb.AppendLine("  <Triggers>");
        sb.AppendLine("    <LogonTrigger>");
        sb.AppendLine("      <Enabled>true</Enabled>");
        sb.AppendLine("      <UserId>" + E(user) + "</UserId>");
        sb.AppendLine("      <Delay>PT15S</Delay>");
        sb.AppendLine("    </LogonTrigger>");
        sb.AppendLine("  </Triggers>");
        sb.AppendLine("  <Principals>");
        sb.AppendLine("    <Principal id=\"Author\">");
        sb.AppendLine("      <UserId>" + E(user) + "</UserId>");
        sb.AppendLine("      <LogonType>InteractiveToken</LogonType>");
        sb.AppendLine("      <RunLevel>HighestAvailable</RunLevel>");
        sb.AppendLine("    </Principal>");
        sb.AppendLine("  </Principals>");
        sb.AppendLine("  <Settings>");
        sb.AppendLine("    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>");
        sb.AppendLine("    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>");
        sb.AppendLine("    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>");
        sb.AppendLine("    <AllowHardTerminate>true</AllowHardTerminate>");
        sb.AppendLine("    <StartWhenAvailable>true</StartWhenAvailable>");
        sb.AppendLine("    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>");
        sb.AppendLine("    <AllowStartOnDemand>true</AllowStartOnDemand>");
        sb.AppendLine("    <Enabled>true</Enabled>");
        sb.AppendLine("    <Hidden>false</Hidden>");
        sb.AppendLine("    <RunOnlyIfIdle>false</RunOnlyIfIdle>");
        sb.AppendLine("    <WakeToRun>false</WakeToRun>");
        sb.AppendLine("    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>");
        sb.AppendLine("    <Priority>7</Priority>");
        sb.AppendLine("  </Settings>");
        sb.AppendLine("  <Actions Context=\"Author\">");
        sb.AppendLine("    <Exec>");
        sb.AppendLine("      <Command>" + E(exePath) + "</Command>");
        if (arguments.Length > 0) sb.AppendLine("      <Arguments>" + E(arguments) + "</Arguments>");
        if (dir.Length > 0) sb.AppendLine("      <WorkingDirectory>" + E(dir) + "</WorkingDirectory>");
        sb.AppendLine("    </Exec>");
        sb.AppendLine("  </Actions>");
        sb.AppendLine("</Task>");
        return sb.ToString();
    }

    /// <summary>Turns the start with Windows on or off. Returns null when it worked, else the reason.</summary>
    public static string? Set(bool on, string? exePath = null, string name = TaskName)
    {
        try
        {
            if (!on)
            {
                RunSchtasks("/Delete /TN \"" + name + "\" /F", out _);
                if (name == TaskName) RunSchtasks("/Delete /TN \"" + OldTaskName + "\" /F", out _);
                return IsEnabled(name) ? "the task is still there" : null;
            }
            exePath ??= Environment.ProcessPath ?? "";
            if (exePath.Length == 0 || !File.Exists(exePath)) return "program not found: " + exePath;
            string user = WindowsIdentity.GetCurrent().Name;
            string xmlPath = Path.Combine(Path.GetTempPath(), "zerkiwatch-task-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                File.WriteAllText(xmlPath, BuildXml(exePath, "tray", user), Encoding.Unicode);
                if (name == TaskName) RunSchtasks("/Delete /TN \"" + OldTaskName + "\" /F", out _);
                int code = RunSchtasks("/Create /TN \"" + name + "\" /XML \"" + xmlPath + "\" /F", out string output);
                if (code != 0) return string.IsNullOrWhiteSpace(output) ? "schtasks exit code " + code : output.Trim();
            }
            finally
            {
                try { File.Delete(xmlPath); } catch { }
            }
            return IsEnabled(name) ? null : "the task was not created";
        }
        catch (Exception ex)
        {
            AppLog.Error("autostart", ex);
            return ex.Message;
        }
    }

    /// <summary>The task as Windows stores it (for the tests).</summary>
    public static string? ReadXml(string name = TaskName)
    {
        int code = RunSchtasks("/Query /TN \"" + name + "\" /XML", out string output);
        return code == 0 ? output : null;
    }

    private static int RunSchtasks(string arguments, out string output)
    {
        output = "";
        var psi = new ProcessStartInfo("schtasks.exe", arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using Process? p = Process.Start(psi);
        if (p == null) return -1;
        Task<string> o = p.StandardOutput.ReadToEndAsync();
        Task<string> e = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(20000))
        {
            try { p.Kill(); } catch { }
            output = "schtasks did not answer";
            return -2;
        }
        output = o.Result + e.Result;
        return p.ExitCode;
    }
}
