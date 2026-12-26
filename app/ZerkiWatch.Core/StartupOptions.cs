using System.Globalization;

namespace ZerkiWatch.Core;

/// <summary>
/// Command line of ZerkiWatch. Only for tests and screenshots (the normal start has no option):
/// --demo (invented numbers, nothing is cut), --demo-cut (same, starting with Internet cut), --tab home|perf|history|settings, --lang xx, --size 1100x720, --quit-on-close.
/// "tray" (or --tray) starts hidden near the clock: this is how the start with Windows launches the program.
/// --bar shows the floating bar, --no-bar hides it (without them the bar follows the saved choice; the demo starts without it);
/// --widget and --no-widget do the same for the desktop widget; --scroll 400 scrolls the Settings or the History tab down (to photograph its lower cards);
/// --range hour|day|week chooses the curves of the History tab and --hover 0.7 shows the little window of the mouse at 70 % of the width of its charts (to photograph them);
/// --toast shows an example of the alert notice two seconds after the start (to photograph it).
/// --remote starts the iPhone remote in the demo too (with a code and a certificate authority of its own, in the temporary folder), --no-remote does not start it,
/// --remote-port 8800 changes its port (8765 is the usual one); --tab iphone opens the iPhone tab.
/// --update uptodate|newer|offline: in the demo, the check for updates gives this answer without any network (to photograph the About card).
/// --welcome shows the welcome window of the first start, --no-welcome never does (without them it only comes when there is no config.txt yet).
/// --theme light|dark|blue|violet|green|gray|auto chooses the colors for this start only (without it: the choice saved in config.txt).
/// --after 1234 waits for the process 1234 to end before anything else (the program starts itself again like this when the theme is changed).
/// </summary>
public sealed class StartupOptions
{
    public bool Demo { get; init; }

    public bool DemoCut { get; init; }

    /// <summary>Closing the window ends the program (normally it stays near the clock). Used by the automatic tests.</summary>
    public bool QuitOnClose { get; init; }

    /// <summary>Start without showing the window (only the icon near the clock).</summary>
    public bool Tray { get; init; }

    /// <summary>True = show the floating bar, false = do not, null = as saved (the demo then starts without it).</summary>
    public bool? Bar { get; init; }

    /// <summary>True = show the desktop widget, false = do not, null = as saved (the demo then starts without it).</summary>
    public bool? Widget { get; init; }

    /// <summary>True = start the iPhone remote (the demo too, with its own authority and code), false = do not, null = as saved (on at first; the demo starts without it).</summary>
    public bool? Remote { get; init; }

    /// <summary>The port of the iPhone remote: 8765, like the PowerShell version.</summary>
    public int RemotePort { get; init; } = 8765;

    /// <summary>The canned answer of the check for updates in the demo: "uptodate", "newer" or "offline" (null = no canned answer).</summary>
    public string? Update { get; init; }

    /// <summary>True = show the welcome window of the first start, false = never, null = only at a first start (no config.txt yet, not the demo).</summary>
    public bool? Welcome { get; init; }

    /// <summary>The colors of this start ("light", "blue"...), null = the saved choice.</summary>
    public string? Theme { get; init; }

    /// <summary>The number of a process to wait for before starting (the one that restarts the program), 0 = none.</summary>
    public int After { get; init; }

    public string Tab { get; init; } = "home";

    public string? Lang { get; init; }

    /// <summary>Show an example of the alert notice shortly after the start (screenshots only).</summary>
    public bool Toast { get; init; }

    /// <summary>How far the Settings tab (or the History tab) is scrolled down at the start, in layout units (0 = at the top).</summary>
    public double Scroll { get; init; }

    /// <summary>The curves the History tab starts with: "hour", "day" or "week" (null = the usual one, a day).</summary>
    public string? Range { get; init; }

    /// <summary>Where the little window of the mouse is shown on the charts of the History tab, from 0 (left) to 1 (right); a negative number = not shown.</summary>
    public double Hover { get; init; } = -1;

    public int Width { get; init; } = 1060;

    public int Height { get; init; } = 700;

    public static StartupOptions Parse(IEnumerable<string> args)
    {
        bool demo = false, demoCut = false, quitOnClose = false, tray = false, toast = false;
        bool? bar = null;
        bool? widget = null;
        bool? remote = null;
        bool? welcome = null;
        string? update = null;
        string? theme = null;
        int after = 0;
        int remotePort = 8765;
        string tab = "home";
        string? lang = null;
        string? range = null;
        int width = 1060, height = 700;
        double scroll = 0;
        double hover = -1;
        string[] a = args.ToArray();
        for (int i = 0; i < a.Length; i++)
        {
            string arg = a[i];
            string name = arg;
            string? value = null;
            int eq = arg.IndexOf('=');
            if (arg.StartsWith("--", StringComparison.Ordinal) && eq > 2)
            {
                name = arg.Substring(0, eq);
                value = arg.Substring(eq + 1);
            }
            switch (name.ToLowerInvariant())
            {
                case "--demo": demo = true; break;
                case "--demo-cut": demo = true; demoCut = true; break;
                case "--quit-on-close": quitOnClose = true; break;
                case "--tray":
                case "tray": tray = true; break;
                case "--bar": bar = true; break;
                case "--no-bar": bar = false; break;
                case "--widget": widget = true; break;
                case "--no-widget": widget = false; break;
                case "--remote": remote = true; break;
                case "--no-remote": remote = false; break;
                case "--welcome": welcome = true; break;
                case "--no-welcome": welcome = false; break;
                case "--update":
                    value ??= i + 1 < a.Length ? a[++i] : null;
                    if (!string.IsNullOrWhiteSpace(value)) update = value.Trim().ToLowerInvariant();
                    break;
                case "--theme":
                    value ??= i + 1 < a.Length ? a[++i] : null;
                    if (!string.IsNullOrWhiteSpace(value)) theme = value.Trim().ToLowerInvariant();
                    break;
                case "--after":
                    value ??= i + 1 < a.Length ? a[++i] : null;
                    if (value != null && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid) && pid > 0) after = pid;
                    break;
                case "--remote-port":
                    value ??= i + 1 < a.Length ? a[++i] : null;
                    if (value != null && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int port)) remotePort = Math.Max(1024, Math.Min(65535, port));
                    break;
                case "--tab":
                    value ??= i + 1 < a.Length ? a[++i] : null;
                    if (value != null) tab = value.Trim().ToLowerInvariant();
                    break;
                case "--lang":
                    value ??= i + 1 < a.Length ? a[++i] : null;
                    if (!string.IsNullOrWhiteSpace(value)) lang = value.Trim().ToLowerInvariant();
                    break;
                case "--toast": toast = true; break;
                case "--scroll":
                    value ??= i + 1 < a.Length ? a[++i] : null;
                    if (value != null && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double sc)) scroll = Math.Max(0, Math.Min(20000, sc));
                    break;
                case "--range":
                    value ??= i + 1 < a.Length ? a[++i] : null;
                    if (!string.IsNullOrWhiteSpace(value)) range = value.Trim().ToLowerInvariant();
                    break;
                case "--hover":
                    value ??= i + 1 < a.Length ? a[++i] : null;
                    if (value != null && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double hv)) hover = Math.Max(0, Math.Min(1, hv));
                    break;
                case "--size":
                    value ??= i + 1 < a.Length ? a[++i] : null;
                    if (value != null)
                    {
                        string[] wh = value.ToLowerInvariant().Split('x');
                        if (wh.Length == 2
                            && int.TryParse(wh[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int w)
                            && int.TryParse(wh[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int h))
                        {
                            width = Math.Max(640, Math.Min(4000, w));
                            height = Math.Max(480, Math.Min(3000, h));
                        }
                    }
                    break;
            }
        }
        return new StartupOptions { Demo = demo, DemoCut = demoCut, QuitOnClose = quitOnClose, Tray = tray, Toast = toast, Bar = bar, Widget = widget, Remote = remote, RemotePort = remotePort, Welcome = welcome, Update = update, Theme = theme, After = after, Tab = tab, Lang = lang, Scroll = scroll, Range = range, Hover = hover, Width = width, Height = height };
    }
}
