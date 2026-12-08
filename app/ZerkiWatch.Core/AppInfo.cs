using System.Reflection;

namespace ZerkiWatch.Core;

/// <summary>Name, version and folders of the application.</summary>
public static class AppInfo
{
    public const string Name = "ZerkiWatch";

    /// <summary>Version of the C# application (3 numbers), set once in app/Directory.Build.props.</summary>
    public static string Version { get; } = typeof(AppInfo).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    /// <summary>%APPDATA%\ZerkiWatch: the same folder as the PowerShell version (settings, history, PIN stay in place).</summary>
    public static string ConfigDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Name);
}
