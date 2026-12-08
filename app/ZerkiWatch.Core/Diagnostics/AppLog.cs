using System.Text;

namespace ZerkiWatch.Core.Diagnostics;

/// <summary>Small text log in %APPDATA%\ZerkiWatch\app.log. Never throws (a log must not be able to break the application).</summary>
public static class AppLog
{
    private static readonly object Gate = new();

    public static string FilePath { get; set; } = Path.Combine(AppInfo.ConfigDir, "app.log");

    public static void Info(string message) => Write("INFO ", message);

    public static void Error(string where, Exception? ex) => Write("ERROR", where + ": " + (ex?.ToString() ?? "(no exception)"));

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                string? dir = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                try { if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 512 * 1024) File.Delete(FilePath); } catch { }
                File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + level + " " + message + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch
        {
            // nothing to do: the log is best effort
        }
    }
}
