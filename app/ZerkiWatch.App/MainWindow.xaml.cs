using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
using ZerkiWatch.Core.Alerts;
using ZerkiWatch.Core.Config;
using ZerkiWatch.Core.Diagnostics;
using ZerkiWatch.Core.Firewall;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Modes;
using ZerkiWatch.Core.Monitoring;
using ZerkiWatch.Core.Platform;
using ZerkiWatch.Tray;

namespace ZerkiWatch;

public sealed partial class MainWindow : Window
{
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    /// <summary>Numbers of the lines of the menu near the clock (languages come after LangBase).</summary>
    private enum Cmd
    {
        Open = 1,
        Toggle,
        Cut15,
        Cut30,
        Cut60,
        CutTomorrow,
        CutCancel,
        LangAuto,
        Settings,
        Autostart,
        OpenLog,
        Quit,
        LangBase = 100,
    }

    private readonly StartupOptions _options;
    private readonly ConfigFile _config;
    private readonly ModeController _mode;
    private readonly IMonitorSource _monitor;
    private readonly DispatcherQueue _queue;
    private readonly DispatcherQueueTimer _clock;
    private readonly TrayIcon _tray;
    private readonly AlertEngine _alerts = new();
    private readonly SingleInstance? _single;
    private bool _demoAutostart;
    private int _seconds;
    private bool _quitting;
    private bool _hintShown;

    private enum Tab
    {
        Home,
        Perf,
        Settings,
    }

    public MainWindow(StartupOptions options, SingleInstance? single = null)
    {
        _options = options;
        _single = single;

        // language first: the pages read their texts while they are built
        _config = ConfigFile.Load(Path.Combine(AppInfo.ConfigDir, "config.txt"));
        Lang.Select(options.Lang ?? _config.Get("Lang"));

        InitializeComponent();
        _queue = DispatcherQueue;
        Title = "ZerkiWatch";
        TitleVersion.Text = AppInfo.Version + (options.Demo ? "   DEMO" : "");
        TabHome.Content = Lang.T("ui.tab_home");
        TabPerf.Content = Lang.T("ui.tab_perf");
        TabSettings.Content = Lang.T("ui.tab_settings");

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
            _monitor = new MonitorService { WantedDisks = HardwareSampler.WantedFromConfig(_config) };
            _alerts.SpeedLimitMbps = _config.GetInt("AlertSpeed", 0, 0, 10000);
            _alerts.CutMinutes = _config.GetInt("AlertCut", 0, 0, 1440);
        }
        if (options.Tray) _monitor.Slow = true;   // started hidden near the clock

        _tray = new TrayIcon { MenuProvider = BuildTrayMenu };
        _tray.DoubleClicked += ShowMain;
        _tray.CommandChosen += OnTrayCommand;

        _mode.Changed += (_, _) => _queue.TryEnqueue(OnModeChanged);
        _mode.TimedCutStarted += (_, until) => _queue.TryEnqueue(() =>
            _tray.Balloon("ZerkiWatch", Lang.Tf("bal.cut_timed", until.ToLocalTime().ToString("t", Lang.Culture)), false));
        _mode.TimedCutEnded += (_, _) => _queue.TryEnqueue(() =>
            _tray.Balloon("ZerkiWatch", Lang.T("bal.cut_end"), false));
        _monitor.Updated += snapshot => _queue.TryEnqueue(() =>
        {
            CheckAlerts(snapshot);
            OnSnapshot(snapshot);
        });
        Home.PowerClicked += () => _ = _mode.ToggleAsync();
        Home.RetestClicked += () => _ = _mode.RetestAsync();
        Home.CutClicked += kind => _ = _mode.StartTimedCutAsync(kind);
        TabHome.Click += (_, _) => ShowTab(Tab.Home);
        TabPerf.Click += (_, _) => ShowTab(Tab.Perf);
        TabSettings.Click += (_, _) => ShowTab(Tab.Settings);
        SettingsView.LanguageChosen += SetLanguage;
        SettingsView.AutostartChanged += on => _ = SetAutostartAsync(on);
        SettingsView.AlertSpeedChanged += v =>
        {
            _alerts.SpeedLimitMbps = v;
            SaveSetting("AlertSpeed", v.ToString());
        };
        SettingsView.AlertCutChanged += v =>
        {
            _alerts.CutMinutes = v;
            SaveSetting("AlertCut", v.ToString());
        };
        SettingsView.DisksChanged += letters =>
        {
            _monitor.WantedDisks = letters;
            HardwareSampler.WantedToConfig(_config, letters);
            SaveConfig();
        };
        ShowTab(options.Tab switch
        {
            "perf" or "performance" => Tab.Perf,
            "settings" or "set" => Tab.Settings,
            _ => Tab.Home,
        });
        RefreshSettings();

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

        // the cross of the window keeps the program near the clock (like the PowerShell version)
        AppWindow.Closing += (_, e) =>
        {
            if (_quitting || _options.QuitOnClose) return;
            e.Cancel = true;
            AppWindow.Hide();
            if (!_hintShown)
            {
                _hintShown = true;
                _tray.Balloon("ZerkiWatch", Lang.T("bal.minimized"), false);
            }
        };
        // hidden near the clock: nothing to draw, and the slow measures (graphics card, disks) can wait
        AppWindow.Changed += (sender, args) =>
        {
            if (args.DidVisibilityChange) _monitor.Slow = !sender.IsVisible;
        };
        Closed += (_, _) =>
        {
            _clock.Stop();
            try { _tray.Dispose(); } catch (Exception ex) { AppLog.Error("stop tray", ex); }
            try { _monitor.Dispose(); } catch (Exception ex) { AppLog.Error("stop monitor", ex); }
            try { _single?.Dispose(); } catch (Exception ex) { AppLog.Error("stop single instance", ex); }
            AppLog.Info("window closed");
        };

        // a second start of the program asks this one to show its window
        _single?.ListenForShow(() => _queue.TryEnqueue(ShowMain));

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
        bool local = _mode.Mode == NetMode.Local;
        TitleDot.Fill = Palette.Brush(local ? "ZwRed" : "ZwGreen");
        _tray.SetState(local, "ZerkiWatch - " + Lang.T(local ? "short.local" : "short.on"));
    }

    private void OnSnapshot(MonitorSnapshot s)
    {
        if (!AppWindow.IsVisible) return;   // hidden near the clock: the screens are brought up to date when the window comes back
        Home.ShowMonitor(s);
        Perf.ShowMonitor(s);
        SettingsView.ShowDrives(s.Hardware.AllDrives, _monitor.WantedDisks ?? s.Hardware.Disks.Select(d => d.Letter).ToList());
        Footer.Text = Lang.Tf("tip.net", s.AdapterName.Length > 0 ? s.AdapterName : Lang.T("tip.net_none"))
            + "   ·   " + Lang.Tf("tip.link", Fmt.Link(s.LinkMbps))
            + "   ·   " + Lang.Tf("tip.total", Fmt.Bytes(s.TotalRxBytes), Fmt.Bytes(s.TotalTxBytes));
    }

    private void ShowTab(Tab tab)
    {
        Home.Visibility = tab == Tab.Home ? Visibility.Visible : Visibility.Collapsed;
        Perf.Visibility = tab == Tab.Perf ? Visibility.Visible : Visibility.Collapsed;
        SettingsView.Visibility = tab == Tab.Settings ? Visibility.Visible : Visibility.Collapsed;
        StyleTab(TabHome, tab == Tab.Home);
        StyleTab(TabPerf, tab == Tab.Perf);
        StyleTab(TabSettings, tab == Tab.Settings);
        if (tab == Tab.Settings) RefreshSettings();   // the start with Windows may have been changed from elsewhere
    }

    private static void StyleTab(Button tab, bool selected)
    {
        tab.Background = selected ? Palette.Brush("ZwCard") : new SolidColorBrush(Colors.Transparent);
        tab.Foreground = Palette.Brush(selected ? "ZwText" : "ZwMuted");
        tab.FontWeight = selected ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
    }

    /// <summary>Brings the window back (from the icon near the clock).</summary>
    private void ShowMain()
    {
        try
        {
            AppWindow.Show();
            if (AppWindow.Presenter is OverlappedPresenter p && p.State == OverlappedPresenterState.Minimized) p.Restore();
            Activate();
            SetForegroundWindow(WindowNative.GetWindowHandle(this));
            OnSnapshot(_monitor.Latest);
        }
        catch (Exception ex) { AppLog.Error("show window", ex); }
    }

    private void Quit()
    {
        _quitting = true;
        Close();
    }

    private void SetLanguage(string code)
    {
        if (code.Length == 0) _config.Remove("Lang");
        else _config.Set("Lang", code);
        if (!_options.Demo) _config.Save();
        Lang.Select(code.Length == 0 ? null : code);
        TabHome.Content = Lang.T("ui.tab_home");
        TabPerf.Content = Lang.T("ui.tab_perf");
        TabSettings.Content = Lang.T("ui.tab_settings");
        Home.ApplyTexts();
        Perf.ApplyTexts();
        RefreshSettings();
        OnModeChanged();
        OnSnapshot(_monitor.Latest);
    }

    private List<TrayMenuItem> BuildTrayMenu()
    {
        bool local = _mode.Mode == NetMode.Local;
        bool free = !_mode.Busy;
        var timed = new List<TrayMenuItem>
        {
            new() { Id = (int)Cmd.Cut15, Text = Lang.T("menu.cut_15"), Enabled = free },
            new() { Id = (int)Cmd.Cut30, Text = Lang.T("menu.cut_30"), Enabled = free },
            new() { Id = (int)Cmd.Cut60, Text = Lang.T("menu.cut_60"), Enabled = free },
            new() { Id = (int)Cmd.CutTomorrow, Text = Lang.T("menu.cut_tomorrow"), Enabled = free },
        };
        if (_mode.CutUntilUtc != null && local)
        {
            timed.Add(TrayMenuItem.Line());
            timed.Add(new TrayMenuItem { Id = (int)Cmd.CutCancel, Text = Lang.T("menu.cut_cancel") });
        }

        string wanted = _config.Get("Lang");
        var languages = new List<TrayMenuItem>
        {
            new() { Id = (int)Cmd.LangAuto, Text = Lang.T("menu.lang_auto"), Checked = wanted.Length == 0 },
        };
        int i = 0;
        foreach (string code in Lang.Db.Codes)
        {
            languages.Add(new TrayMenuItem { Id = (int)Cmd.LangBase + i, Text = Lang.Db.NameOf(code), Checked = wanted == code });
            i++;
        }

        return new List<TrayMenuItem>
        {
            new() { Id = (int)Cmd.Open, Text = Lang.T("menu.open") },
            TrayMenuItem.Line(),
            new() { Id = (int)Cmd.Toggle, Text = Lang.T(local ? "menu.restore" : "menu.cut"), Enabled = free },
            new() { Text = Lang.T("menu.cut_timed"), Children = timed },
            TrayMenuItem.Line(),
            new() { Text = Lang.T("menu.language"), Children = languages },
            new() { Id = (int)Cmd.Settings, Text = Lang.T("menu.settings") },
            new() { Id = (int)Cmd.Autostart, Text = Lang.T("menu.auto"), Checked = AutostartOn() },
            new() { Id = (int)Cmd.OpenLog, Text = Lang.T("menu.log") },
            TrayMenuItem.Line(),
            new() { Id = (int)Cmd.Quit, Text = Lang.T("menu.quit") },
        };
    }

    private void OnTrayCommand(int id)
    {
        if (id >= (int)Cmd.LangBase)
        {
            var codes = new List<string>(Lang.Db.Codes);
            int index = id - (int)Cmd.LangBase;
            if (index >= 0 && index < codes.Count) SetLanguage(codes[index]);
            return;
        }
        switch ((Cmd)id)
        {
            case Cmd.Open: ShowMain(); break;
            case Cmd.Toggle: _ = _mode.ToggleAsync(); break;
            case Cmd.Cut15: _ = _mode.StartTimedCutAsync(TimedCutKind.Minutes15); break;
            case Cmd.Cut30: _ = _mode.StartTimedCutAsync(TimedCutKind.Minutes30); break;
            case Cmd.Cut60: _ = _mode.StartTimedCutAsync(TimedCutKind.Minutes60); break;
            case Cmd.CutTomorrow: _ = _mode.StartTimedCutAsync(TimedCutKind.TomorrowAt7); break;
            case Cmd.CutCancel: _ = _mode.StartTimedCutAsync(TimedCutKind.Cancel); break;
            case Cmd.LangAuto: SetLanguage(""); break;
            case Cmd.Settings:
                ShowMain();
                ShowTab(Tab.Settings);
                break;
            case Cmd.Autostart: _ = SetAutostartAsync(!AutostartOn()); break;
            case Cmd.OpenLog: OpenLog(); break;
            case Cmd.Quit: Quit(); break;
        }
    }

    private bool AutostartOn() => _options.Demo ? _demoAutostart : Autostart.IsEnabled();

    private void RefreshSettings()
    {
        SettingsView.Load(_config.Get("Lang"), AutostartOn(), _alerts.SpeedLimitMbps, _alerts.CutMinutes);
    }

    /// <summary>Turns the start with Windows on or off (the demo only pretends).</summary>
    private async Task SetAutostartAsync(bool on)
    {
        if (_options.Demo)
        {
            _demoAutostart = on;
        }
        else
        {
            string? error = await Task.Run(() => Autostart.Set(on));
            if (error != null)
            {
                AppLog.Info("start with Windows: " + error);
                _tray.Balloon("ZerkiWatch", Lang.Tf("bal.autostart_fail", error), true);
            }
        }
        SettingsView.ShowAutostart(AutostartOn());
    }

    private void SaveSetting(string key, string value)
    {
        _config.Set(key, value);
        SaveConfig();
    }

    private void SaveConfig()
    {
        if (!_options.Demo) _config.Save();
    }

    /// <summary>The two optional alerts: traffic too high for 10 seconds, Internet cut for too long.</summary>
    private void CheckAlerts(MonitorSnapshot s)
    {
        string top = s.Apps.Count > 0 ? s.Apps[0].Name : "";
        foreach (Alert a in _alerts.Check(s.DlMbps + s.UlMbps, top, _mode.Mode == NetMode.Local, _mode.CutUntilUtc != null, DateTime.UtcNow))
        {
            string text = a.Kind == AlertKind.Cut
                ? Lang.Tf("bal.alert_cut", a.Minutes)
                : a.App.Length > 0
                    ? Lang.Tf("bal.alert_speed_app", a.Mbps.ToString("0", Lang.Culture), a.App)
                    : Lang.Tf("bal.alert_speed", a.Mbps.ToString("0", Lang.Culture));
            AppLog.Info("alert: " + text);
            _tray.Balloon("ZerkiWatch", text, true);
        }
    }

    private static void OpenLog()
    {
        try { Process.Start(new ProcessStartInfo(AppLog.FilePath) { UseShellExecute = true }); }
        catch (Exception ex) { AppLog.Error("open log", ex); }
    }
}
