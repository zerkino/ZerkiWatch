using System.Reflection;

namespace ZerkiWatch.Core;

/// <summary>Name, version and folders of the application.</summary>
public static class AppInfo
{
    public const string Name = "ZerkiWatch";

    /// <summary>Version of the C# application (3 numbers), set once in app/Directory.Build.props.</summary>
    public static string Version { get; } = typeof(AppInfo).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    /// <summary>The version with its label when it has one ("8.0.0-preview.1"), as set in app/Directory.Build.props: this is what is compared with the releases on GitHub.</summary>
    public static string FullVersion { get; } = ReadFullVersion();

    private static string ReadFullVersion()
    {
        string? text = typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(text)) return Version;
        int plus = text.IndexOf('+');   // "+" and the commit: added by the build
        return (plus > 0 ? text.Substring(0, plus) : text).Trim();
    }

    /// <summary>%APPDATA%\ZerkiWatch: the same folder as the PowerShell version (settings, history, PIN stay in place).</summary>
    public static string ConfigDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Name);
}
