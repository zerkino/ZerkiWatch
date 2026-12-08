using System;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using ZerkiWatch.Core;
using ZerkiWatch.Core.Diagnostics;

namespace ZerkiWatch;

public partial class App : Application
{
    private Window? _window;

    public App()
    {
        AppLog.Info("ZerkiWatch " + AppInfo.Version + " starts");
        UnhandledException += (sender, e) => AppLog.Error("UnhandledException", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (sender, e) => AppLog.Error("AppDomain.UnhandledException", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (sender, e) => AppLog.Error("UnobservedTaskException", e.Exception);
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            _window = new MainWindow();
            _window.Activate();
            AppLog.Info("main window shown");
        }
        catch (Exception ex)
        {
            AppLog.Error("OnLaunched", ex);
            throw;
        }
    }
}
