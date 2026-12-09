using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using WinRT.Interop;
using ZerkiWatch.Core;
using ZerkiWatch.Core.Config;
using ZerkiWatch.Core.Diagnostics;
using ZerkiWatch.Core.Firewall;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Modes;
using ZerkiWatch.Core.Monitoring;

namespace ZerkiWatch;

public sealed partial class MainWindow : Window
{
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    private readonly StartupOptions _options;
    private readonly ModeController _mode;
    private readonly IMonitorSource _monitor;
    private readonly DispatcherQueue _queue;
    private readonly DispatcherQueueTimer _clock;
    private int _seconds;

    public MainWindow(StartupOptions options)
    {
        _options = options;

        // language first: the pages read their texts while they are built
        ConfigFile config = ConfigFile.Load(Path.Combine(AppInfo.ConfigDir, "config.txt"));
        Lang.Select(options.Lang ?? config.Get("Lang"));

        InitializeComponent();
        _queue = DispatcherQueue;
        Title = "ZerkiWatch";
        TitleVersion.Text = AppInfo.Version + (options.Demo ? "   DEMO" : "");
        TabHome.Content = Lang.T("ui.tab_home");
        TabPerf.Content = Lang.T("ui.tab_perf");

        SetupWindow();

        if (options.Demo)
        {
            // invented numbers, a fake firewall and a temporary folder: nothing real is read, cut or written
            string dir = Path.Combine(Path.GetTempPath(), "ZerkiWatch-demo");
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            var fake = new FakeFirewall { Mode = options.DemoCut ? NetMode.Local : NetMode.Internet, Delay = 700 };
            _mode = new ModeController(fake, dir, () => Task.FromResult(new NetTests(fake.Mode == NetMode.Internet, true)));
            _monitor = new DemoMonitor();
        }
        else
        {
            _mode = new ModeController(new WindowsFirewall(), AppInfo.ConfigDir);
            _monitor = new MonitorService();
        }

        _mode.Changed += (_, _) => _queue.TryEnqueue(OnModeChanged);
        _monitor.Updated += snapshot => _queue.TryEnqueue(() => OnSnapshot(snapshot));
        Home.PowerClicked += () => _ = _mode.ToggleAsync();
        Home.RetestClicked += () => _ = _mode.RetestAsync();
        Home.CutClicked += kind => _ = _mode.StartTimedCutAsync(kind);
        TabHome.Click += (_, _) => ShowTab(false);
        TabPerf.Click += (_, _) => ShowTab(true);
        ShowTab(options.Tab == "perf" || options.Tab == "performance");

        _clock = _queue.CreateTimer();
        _clock.Interval = TimeSpan.FromSeconds(1);
        _clock.IsRepeating = true;
        _clock.Tick += async (_, _) =>
        {
            _seconds++;
            try
            {
                await _mode.TickAsync();   // brings Internet back when a timed cut is over
                if (_seconds % 5 == 0) await _mode.RefreshAsync();   // the iPhone or the other version may have changed it
            }
            catch (Exception ex) { AppLog.Error("clock", ex); }
        };

        Closed += (_, _) =>
        {
            _clock.Stop();
            try { _monitor.Dispose(); } catch (Exception ex) { AppLog.Error("stop monitor", ex); }
            AppLog.Info("window closed");
        };

        _mode.LoadCached();
        OnModeChanged();
        _monitor.Start();
        _clock.Start();
        _ = StartAsync();
    }

    private async Task StartAsync()
    {
        try
        {
            await _mode.RefreshAsync();
            await _mode.RetestAsync();
            if (_options.DemoCut) await _mode.StartTimedCutAsync(TimedCutKind.Minutes30);
        }
        catch (Exception ex)
        {
            AppLog.Error("start", ex);
        }
    }

    private void SetupWindow()
    {
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBarArea);
        try
        {
            if (AppWindowTitleBar.IsCustomizationSupported())
            {
                AppWindowTitleBar bar = AppWindow.TitleBar;
                bar.ButtonBackgroundColor = Colors.Transparent;
                bar.ButtonInactiveBackgroundColor = Colors.Transparent;
                bar.ButtonForegroundColor = Palette.Col("ZwText");
                bar.ButtonInactiveForegroundColor = Palette.Col("ZwMuted");
                bar.ButtonHoverBackgroundColor = Windows.UI.Color.FromArgb(0xFF, 0x2A, 0x2E, 0x38);
                bar.ButtonHoverForegroundColor = Colors.White;
                bar.ButtonPressedBackgroundColor = Windows.UI.Color.FromArgb(0xFF, 0x33, 0x38, 0x45);
                bar.ButtonPressedForegroundColor = Colors.White;
            }
        }
        catch (Exception ex) { AppLog.Error("title bar", ex); }

        try { AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "ZerkiWatch.ico")); }
        catch (Exception ex) { AppLog.Error("window icon", ex); }

        try
        {
            IntPtr hwnd = WindowNative.GetWindowHandle(this);
            double scale = Math.Max(1.0, GetDpiForWindow(hwnd) / 96.0);
            RectInt32 area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
            int w = (int)Math.Min(area.Width - 24, _options.Width * scale);
            int h = (int)Math.Min(area.Height - 24, _options.Height * scale);
            AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h));
        }
        catch (Exception ex) { AppLog.Error("window size", ex); }
    }

    private void OnModeChanged()
    {
        Home.ShowMode(_mode);
        TitleDot.Fill = Palette.Brush(_mode.Mode == NetMode.Local ? "ZwRed" : "ZwGreen");
    }

    private void OnSnapshot(MonitorSnapshot s)
    {
        Home.ShowMonitor(s);
        Perf.ShowMonitor(s);
        Footer.Text = Lang.Tf("tip.net", s.AdapterName.Length > 0 ? s.AdapterName : Lang.T("tip.net_none"))
            + "   ·   " + Lang.Tf("tip.link", Fmt.Link(s.LinkMbps))
            + "   ·   " + Lang.Tf("tip.total", Fmt.Bytes(s.TotalRxBytes), Fmt.Bytes(s.TotalTxBytes));
    }

    private void ShowTab(bool perf)
    {
        Home.Visibility = perf ? Visibility.Collapsed : Visibility.Visible;
        Perf.Visibility = perf ? Visibility.Visible : Visibility.Collapsed;
        StyleTab(TabHome, !perf);
        StyleTab(TabPerf, perf);
    }

    private static void StyleTab(Button tab, bool selected)
    {
        tab.Background = selected ? Palette.Brush("ZwCard") : new SolidColorBrush(Colors.Transparent);
        tab.Foreground = Palette.Brush(selected ? "ZwText" : "ZwMuted");
        tab.FontWeight = selected ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
    }
}
