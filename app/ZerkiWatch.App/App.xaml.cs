using System;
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

namespace ZerkiWatch;

public partial class App : Application
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    private Window? _window;
    private int _unhandled;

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
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            StartupOptions options = StartupOptions.Parse(Environment.GetCommandLineArgs().Skip(1));
            AppLog.Info("options: demo=" + options.Demo + " demoCut=" + options.DemoCut + " tray=" + options.Tray + " tab=" + options.Tab + " lang=" + (options.Lang ?? "(auto)"));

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
