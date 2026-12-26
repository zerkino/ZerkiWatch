using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using ZerkiWatch.Core;
using ZerkiWatch.Core.Config;
using ZerkiWatch.Core.Diagnostics;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Platform;
using ZerkiWatch.Core.Theme;

namespace ZerkiWatch;

public partial class App : Application
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    private Window? _window;
    private int _unhandled;
    private ThemeKind _theme = ThemeKind.Dark;
    private string _themeChoice = AppTheme.Default;

    public App()
    {
        AppLog.Info("ZerkiWatch " + AppInfo.Version + " starts");
        UnhandledException += (sender, e) =>
        {
            // written in the log (the first ones: an error that comes back every second must not fill the disk) and survived: a small failure of a screen is no reason to close a program
            // that watches the network. Not in the log of the next start only: the crash of a late measure used to end the program with an error message from Windows.
            if (_unhandled++ < 20) AppLog.Error("UnhandledException", e.Exception);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (sender, e) => AppLog.Error("AppDomain.UnhandledException", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (sender, e) => AppLog.Error("UnobservedTaskException", e.Exception);
        InitializeComponent();
        ChooseTheme();
    }

    /// <summary>
    /// Reads the chosen theme (--theme of the command line, else the key Theme of config.txt, else dark) and, for the light theme, asks Windows for its light style
    /// of switches, boxes, menus and dialogs: that is only possible here, in the constructor. The colors are given later (<see cref="ApplyColors"/>), because Windows
    /// refuses to hand over the resources of the program from the constructor (a real run says "Catastrophic failure" there).
    /// A failure is written in the log and leaves the dark theme of App.xaml.
    /// </summary>
    private void ChooseTheme()
    {
        try
        {
            StartupOptions options = StartupOptions.Parse(Environment.GetCommandLineArgs().Skip(1));
            string saved = options.Theme ?? ConfigFile.Load(Path.Combine(AppInfo.ConfigDir, "config.txt")).Get(AppTheme.ConfigKey);
            _themeChoice = AppTheme.Normalize(saved);
            _theme = AppTheme.Resolve(saved, AppTheme.WindowsUsesLightTheme());
        }
        catch (Exception ex)
        {
            AppLog.Error("theme", ex);
            return;
        }

        if (!AppTheme.IsLight(_theme)) return;
        try
        {
            RequestedTheme = ApplicationTheme.Light;   // App.xaml says Dark: only the light theme changes it
        }
        catch (Exception ex)
        {
            // not fatal: every window also asks for the light style itself (RequestedTheme of its root element), only a few popups could stay dark
            AppLog.Info("theme: Windows cannot be asked for its light style from the constructor (" + ex.GetType().Name + ": " + ex.Message + "), the windows ask for it themselves");
        }
    }

    /// <summary>
    /// Gives the brushes of App.xaml the colors of the chosen theme. Called once, before the first window exists, so that every screen, shape and gradient built
    /// afterwards has them. A failure is written in the log and leaves the dark theme of App.xaml.
    /// </summary>
    private void ApplyColors()
    {
        try
        {
            Palette.Apply(_theme, Resources);
            AppLog.Info("theme: " + _theme + " (choice: " + _themeChoice + ")");
        }
        catch (Exception ex)
        {
            AppLog.Error("theme", ex);
        }
    }

    /// <summary>
    /// The program that started this one (to apply a theme) is closing: wait until it is gone, because it holds the "one at a time" lock until then.
    /// Nothing to wait for when it is already gone.
    /// </summary>
    private static void WaitForEnd(int processId)
    {
        try
        {
            using Process previous = Process.GetProcessById(processId);
            bool gone = previous.WaitForExit(20000);
            AppLog.Info(gone ? "restart: the previous program is gone" : "restart: the previous program is still there after 20 seconds");
        }
        catch (ArgumentException)
        {
            AppLog.Info("restart: the previous program is already gone");   // no process with this number any more
        }
        catch (Exception ex)
        {
            AppLog.Error("restart: waiting for the previous program", ex);
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            StartupOptions options = StartupOptions.Parse(Environment.GetCommandLineArgs().Skip(1));
            AppLog.Info("options: demo=" + options.Demo + " demoCut=" + options.DemoCut + " tray=" + options.Tray + " tab=" + options.Tab + " lang=" + (options.Lang ?? "(auto)"));

            if (options.After > 0) WaitForEnd(options.After);

            SingleInstance? single = null;
            if (!options.Demo)
            {
                // one ZerkiWatch at a time (the demo may run next to the real one)
                try { single = new SingleInstance(); }
                catch (Exception ex) { AppLog.Error("single instance", ex); }
                if (single != null && !single.IsFirst)
                {
                    AppLog.Info("ZerkiWatch is already running: asking it to show its window");
                    single.SignalFirst();
                    single.Dispose();
                    Exit();
                    return;
                }
                if (SingleInstance.OldScriptRunning())
                {
                    AppLog.Info("the script version (ZerkiWatch.bat) is running: this one does not start");
                    Lang.Select(options.Lang ?? ConfigFile.Load(Path.Combine(AppInfo.ConfigDir, "config.txt")).Get("Lang"));
                    MessageBoxW(IntPtr.Zero, Lang.T("err.oldscript"), "ZerkiWatch", 0x40 | 0x10000 | 0x40000);   // information icon, in front
                    single?.Dispose();
                    Exit();
                    return;
                }
            }

            ApplyColors();   // before any window: the brushes are shared, the screens built next take the colors of the theme
            _window = new MainWindow(options, single);
            if (!options.Tray) _window.Activate();
            AppLog.Info(options.Tray ? "started hidden near the clock" : "main window shown");
        }
        catch (Exception ex)
        {
            AppLog.Error("OnLaunched", ex);
            throw;
        }
    }
}
