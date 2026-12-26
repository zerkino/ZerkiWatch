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
using ZerkiWatch.Bar;
using ZerkiWatch.Core;
using ZerkiWatch.Core.Alerts;
using ZerkiWatch.Core.Bar;
using ZerkiWatch.Core.Config;
using ZerkiWatch.Core.Diagnostics;
using ZerkiWatch.Core.Firewall;
using ZerkiWatch.Core.History;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Modes;
using ZerkiWatch.Core.Monitoring;
using ZerkiWatch.Core.Platform;
using ZerkiWatch.Core.Theme;
using ZerkiWatch.Core.Update;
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
        BarShow,
        BarCompact,
        BarTop,
        BarSmall,
        BarNormal,
        BarBig,
        BarReset,
        BarMini,
        BarFull,
        WidgetShow,
        WidgetTop,
        WidgetSmall,
        WidgetNormal,
        WidgetBig,
        WidgetReset,
        History,
        Remote,
        Wizard,
        BarDock,
        LangBase = 100,
        BarItemBase = 200,
    }

    /// <summary>The three sizes of the menu (same values as the PowerShell version).</summary>
    private const double SmallScale = 0.85;
    private const double NormalScale = 1.0;
    private const double BigScale = 1.25;

    private readonly StartupOptions _options;
    private readonly ConfigFile _config;
    private readonly ModeController _mode;
    private readonly IMonitorSource _monitor;
    private readonly DispatcherQueue _queue;
    private readonly DispatcherQueueTimer _clock;
    private readonly TrayIcon _tray;
    private readonly AlertEngine _alerts = new();
    private readonly SingleInstance? _single;
    private readonly BarSettings _barSettings;
    private readonly BarWindow _bar;
    private readonly WidgetWindow _widget;
    private readonly HistoryStore _history;
    private readonly AppTotals _appTotals;
    private readonly HistoryRecorder _recorder;
    private int _historyErrors;
    private bool _fullScreen;
    private bool _demoAutostart;
    private int _seconds;
    private bool _quitting;
    private string _themeChoice = AppTheme.Default;   // the word of the Settings tab (auto, light, dark...), not the theme that is drawn
    private bool _themeRestarting;
    private bool _hintShown;
    private bool _closed;   // set at the very start of the close: whatever was queued for the screens before is not drawn afterwards
    private int _postErrors;

    private enum Tab
    {
        Home,
        Perf,
        History,
        Remote,
        Settings,
    }

    public MainWindow(StartupOptions options, SingleInstance? single = null)
    {
        _options = options;
        _single = single;

        // language first: the pages read their texts while they are built
        _config = ConfigFile.Load(Path.Combine(AppInfo.ConfigDir, "config.txt"));
        Lang.Select(options.Lang ?? _config.Get("Lang"));
        _barSettings = BarSettings.Load(_config);
        // the demo shows the bar only when asked (--bar); the command line can also hide it (--no-bar)
        _barSettings.BarVisible = options.Bar ?? (!options.Demo && _barSettings.BarVisible);
        // same for the desktop widget (--widget, --no-widget); it is off until the user turns it on
        _barSettings.WidgetVisible = options.Widget ?? (!options.Demo && _barSettings.WidgetVisible);

        InitializeComponent();
        _queue = DispatcherQueue;
        _themeChoice = AppTheme.Normalize(options.Theme ?? _config.Get(AppTheme.ConfigKey));
        // the colors come from App.xaml (given by the theme at the start); this tells the standard controls of the window which style of Windows to wear
        Root.RequestedTheme = Palette.IsLight ? ElementTheme.Light : ElementTheme.Dark;
        Title = "ZerkiWatch";
        TitleVersion.Text = AppInfo.FullVersion + (options.Demo ? "   DEMO" : "");
        TabHome.Content = Lang.T("ui.tab_home");
        TabPerf.Content = Lang.T("ui.tab_perf");
        TabHistory.Content = Lang.T("ui.tab_history");
        TabRemote.Content = Lang.T("ui.tab_iphone");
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
            // a week of invented history, so that the curves, the days, the months and the ranking are full
            _history = new HistoryStore(dir);
            _appTotals = new AppTotals(dir);
            try { DemoHistory.Fill(_history, _appTotals, DateTime.Now); }
            catch (Exception ex) { AppLog.Error("demo history", ex); }
        }
        else
        {
            _mode = new ModeController(new WindowsFirewall(), AppInfo.ConfigDir);
            // the files of the history are the ones of the PowerShell version too: what it recorded is shown as it is
            _history = new HistoryStore(AppInfo.ConfigDir);
            _appTotals = new AppTotals(AppInfo.ConfigDir);
            LoadHistory();
            _monitor = new MonitorService { WantedDisks = HardwareSampler.WantedFromConfig(_config), Totals = _appTotals };
            _alerts.SpeedLimitMbps = _config.GetInt("AlertSpeed", 0, 0, 10000);
            _alerts.CutMinutes = _config.GetInt("AlertCut", 0, 0, 1440);
        }
        _appTotals.Recording = _config.Get("Cumul", "1") != "0";   // on unless config.txt says Cumul=0, like the PowerShell version
        _recorder = new HistoryRecorder(_history);
        HistoryView.Attach(_history, _appTotals);
        if (options.Tray) _monitor.Slow = true;   // started hidden near the clock

        _tray = new TrayIcon(Palette.IsLight) { MenuProvider = BuildTrayMenu };
        _tray.DoubleClicked += ShowMain;
        _tray.CommandChosen += OnTrayCommand;
        _tray.HotkeyPressed += OnHotkey;

        _bar = new BarWindow(_barSettings);
        _bar.ToggleRequested += () => _ = _mode.ToggleAsync();
        _bar.OpenRequested += ShowMain;
        _bar.MenuRequested += (x, y) => Post(() => OnBarMenu(x, y));   // the menu waits for its own click: after this event is over
        _bar.Moved += OnBarMoved;
        _bar.ScaleChanged += OnBarScaleChanged;
        _bar.ShownChanged += UpdateSlow;
        _widget = CreateWidget();
        // the iPhone remote: on at first, like the PowerShell version; the demo only starts it when asked (--remote)
        _remote = CreateRemote();
        _remoteWanted = options.Remote ?? (!options.Demo && _config.GetBool("Remote", true));
        RemoteView.Attach(_remote);
        RemoteView.EnabledChanged += SetRemoteWanted;
        _remote.Changed += (_, _) => Post(RefreshRemote);

        _mode.Changed += (_, _) => Post(OnModeChanged);
        _mode.TimedCutStarted += (_, until) => Post(() =>
            _tray.Balloon("ZerkiWatch", Lang.Tf("bal.cut_timed", until.ToLocalTime().ToString("t", Lang.Culture)), false));
        _mode.TimedCutEnded += (_, _) => Post(() =>
            _tray.Balloon("ZerkiWatch", Lang.T("bal.cut_end"), false));
        _monitor.Updated += snapshot =>
        {
            RecordHistory(snapshot);   // here, on the thread of the measures: it goes on while every window is hidden
            Post(() =>
            {
                CheckAlerts(snapshot);
                UpdateBar(snapshot);
                UpdateWidget(snapshot);
                OnSnapshot(snapshot);
            });
        };
        Home.PowerClicked += () => _ = _mode.ToggleAsync();
        Home.RetestClicked += () => _ = _mode.RetestAsync();
        Home.CutClicked += kind => _ = _mode.StartTimedCutAsync(kind);
        TabHome.Click += (_, _) => ShowTab(Tab.Home);
        TabPerf.Click += (_, _) => ShowTab(Tab.Perf);
        TabHistory.Click += (_, _) => ShowTab(Tab.History);
        TabRemote.Click += (_, _) => ShowTab(Tab.Remote);
        TabSettings.Click += (_, _) => ShowTab(Tab.Settings);
        SettingsView.LanguageChosen += SetLanguage;
        SettingsView.ThemeChosen += SetTheme;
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
        SettingsView.BarShownChanged += SetBarShown;
        SettingsView.BarCompactChanged += SetBarCompact;
        SettingsView.BarTopChanged += SetBarTop;
        SettingsView.BarDockChanged += SetBarDock;
        SettingsView.BarScaleChosen += SetBarScale;
        SettingsView.BarItemsChanged += SetBarItems;
        SettingsView.BarResetRequested += ResetBar;
        SettingsView.WidgetShownChanged += SetWidgetShown;
        SettingsView.WidgetTopChanged += SetWidgetTop;
        SettingsView.WidgetScaleChosen += SetWidgetScale;
        SettingsView.WidgetResetRequested += ResetWidget;
        SettingsView.AlertTestRequested += ShowExampleAlert;
        SettingsView.CumulChanged += SetCumul;
        SettingsView.HotkeyEnabledChanged += SetHotkeyOn;
        SettingsView.HotkeyChosen += SetHotkeyCombo;
        SettingsView.UpdateCheckRequested += () => _ = CheckUpdateAsync(true);
        SettingsView.DownloadRequested += OpenDownloadPage;
        SettingsView.ProjectRequested += () => OpenWeb(UpdateCheck.ProjectPage);
        SettingsView.UpdateOnStartChanged += SetUpdateOnStart;
        // only to photograph the History tab: which curves (--range) and the little window of the mouse (--hover)
        if (options.Range != null) HistoryView.SetRange(RangeOf(options.Range));
        if (options.Hover >= 0) HistoryView.PreviewHover(options.Hover);
        Tab first = options.Tab switch
        {
            "perf" or "performance" => Tab.Perf,
            "history" or "hist" => Tab.History,
            "iphone" or "remote" => Tab.Remote,
            "settings" or "set" => Tab.Settings,
            _ => Tab.Home,
        };
        ApplyHotkey(true);
        ShowTab(first);
        RefreshSettings();
        if (options.Scroll > 0)
        {
            if (first == Tab.History) HistoryView.ScrollTo(options.Scroll);
            else SettingsView.ScrollTo(options.Scroll);
        }

        _clock = _queue.CreateTimer();
        _clock.Interval = TimeSpan.FromSeconds(1);
        _clock.IsRepeating = true;
        _clock.Tick += async (_, _) =>
        {
            if (_closed) return;
            _seconds++;
            KeepBar();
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
            if (_closed || !args.DidVisibilityChange) return;
            try { UpdateSlow(); }
            catch (Exception ex) { AppLog.Error("window visibility", ex); }
        };
        Closed += (_, _) =>
        {
            _closed = true;   // first of all: a measure that is still on its way must not draw on windows that are going away (it ended the program with a crash from time to time)
            _clock.Stop();
            _bar.Shutdown();
            _widget.Shutdown();
            _toast?.Shutdown();
            _remoteGone = true;
            try { _remote.Dispose(); } catch (Exception ex) { AppLog.Error("stop remote", ex); }
            try { _tray.Dispose(); } catch (Exception ex) { AppLog.Error("stop tray", ex); }
            try { _monitor.Dispose(); } catch (Exception ex) { AppLog.Error("stop monitor", ex); }
            try
            {
                // the minute that is going on and the totals of the day and of the programs are written down
                _recorder.Close();
                _appTotals.Save(DateTime.Now);
            }
            catch (Exception ex) { AppLog.Error("stop history", ex); }
            try { _single?.Dispose(); } catch (Exception ex) { AppLog.Error("stop single instance", ex); }
            AppLog.Info("window closed");
        };

        // a second start of the program asks this one to show its window
        _single?.ListenForShow(() => Post(ShowMain));

        _bar.PlaceAt(_barSettings.X, _barSettings.Y);
        _bar.Dock = _barSettings.Dock;   // built into the taskbar: it goes there before it is shown, so it does not jump
        _bar.SetWanted(_barSettings.BarVisible);
        _widget.PlaceAt(_barSettings.WidgetX, _barSettings.WidgetY);
        _widget.SetWanted(_barSettings.WidgetVisible);
        if (options.Toast) ScheduleExampleAlert();
        _mode.LoadCached();
        OnModeChanged();
        _monitor.Start();
        _clock.Start();
        StartUpdateChecks();
        StartWelcome();
        if (_remoteWanted) RemoteDo(() => _remote.StartAsync());
        _ = StartAsync();
    }

    /// <summary>
    /// Runs something on the thread of the screens, unless the window is already closed: a measure, an answer of the firewall or a call of the iPhone that arrives while the program
    /// closes must not touch windows that are going away. A failure is written in the log (the first few times) and never ends the program.
    /// </summary>
    private void Post(Action action)
    {
        _queue.TryEnqueue(() =>
        {
            if (_closed) return;
            try { action(); }
            catch (Exception ex)
            {
                if (_postErrors++ < 5) AppLog.Error("screen update", ex);
            }
        });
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
                bar.ButtonHoverBackgroundColor = Palette.Col("ButtonBackgroundPointerOver");
                bar.ButtonHoverForegroundColor = Palette.Col("ButtonForegroundPointerOver");
                bar.ButtonPressedBackgroundColor = Palette.Col("ButtonBackgroundPressed");
                bar.ButtonPressedForegroundColor = Palette.Col("ButtonForegroundPointerOver");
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
        AppLog.Info("mode: " + (local ? "LOCAL (Internet cut)" : "INTERNET") + (_mode.Busy ? " (changing)" : ""));
        TitleDot.Fill = Palette.Brush(local ? "ZwRed" : "ZwGreen");
        _tray.SetState(local, "ZerkiWatch - " + Lang.T(local ? "short.local" : "short.on"));
        UpdateBar(_monitor.Latest);
        UpdateWidget(_monitor.Latest);
    }

    private void OnSnapshot(MonitorSnapshot s)
    {
        if (!AppWindow.IsVisible) return;   // hidden near the clock: the screens are brought up to date when the window comes back
        Home.ShowMonitor(s);
        Perf.ShowMonitor(s);
        if (HistoryView.Visibility == Visibility.Visible) HistoryView.ShowMonitor(s);
        if (RemoteView.Visibility == Visibility.Visible) RemoteView.ShowLast();
        SettingsView.ShowPreviews(s, _mode.Mode == NetMode.Local, _mode.Busy);
        SettingsView.ShowDrives(s.Hardware.AllDrives, _monitor.WantedDisks ?? s.Hardware.Disks.Select(d => d.Letter).ToList());
        Footer.Text = Lang.Tf("tip.net", s.AdapterName.Length > 0 ? s.AdapterName : Lang.T("tip.net_none"))
            + "   ·   " + Lang.Tf("tip.link", Fmt.Link(s.LinkMbps))
            + "   ·   " + Lang.Tf("tip.total", Fmt.Bytes(s.TotalRxBytes), Fmt.Bytes(s.TotalTxBytes));
    }

    private void ShowTab(Tab tab)
    {
        Home.Visibility = tab == Tab.Home ? Visibility.Visible : Visibility.Collapsed;
        Perf.Visibility = tab == Tab.Perf ? Visibility.Visible : Visibility.Collapsed;
        HistoryView.Visibility = tab == Tab.History ? Visibility.Visible : Visibility.Collapsed;
        RemoteView.Visibility = tab == Tab.Remote ? Visibility.Visible : Visibility.Collapsed;
        SettingsView.Visibility = tab == Tab.Settings ? Visibility.Visible : Visibility.Collapsed;
        StyleTab(TabHome, tab == Tab.Home);
        StyleTab(TabPerf, tab == Tab.Perf);
        StyleTab(TabHistory, tab == Tab.History);
        StyleTab(TabRemote, tab == Tab.Remote);
        StyleTab(TabSettings, tab == Tab.Settings);
        if (tab == Tab.History) HistoryView.OnShown();   // what was measured since the last visit is read again
        if (tab == Tab.Remote) RefreshRemote();
        if (tab == Tab.Settings) RefreshSettings();   // the start with Windows may have been changed from elsewhere
    }

    /// <summary>The measure of every second goes to the history files (this runs on the thread of the measures).</summary>
    private void RecordHistory(MonitorSnapshot snapshot)
    {
        try
        {
            DateTime now = DateTime.Now;
            _recorder.Record(snapshot, now);
            _appTotals.SaveIfDue(snapshot.TimeUtc, now);
        }
        catch (Exception ex)
        {
            // a full disk or a locked file must not stop the program, nor fill the log with one line a second
            if (_historyErrors++ < 3) AppLog.Error("history", ex);
        }
    }

    private void LoadHistory()
    {
        var watch = Stopwatch.StartNew();
        try
        {
            DateTime now = DateTime.Now;
            _history.Load(now);
            _appTotals.Load(now);
            AppLog.Info("history: " + _history.Count + " minutes, " + _appTotals.Count + " program lines, read in " + watch.ElapsedMilliseconds + " ms");
        }
        catch (Exception ex) { AppLog.Error("history", ex); }
    }

    private static HistoryRange RangeOf(string name)
    {
        return name switch
        {
            "hour" or "1h" or "h1" => HistoryRange.Hour,
            "week" or "7d" or "d7" => HistoryRange.Week,
            _ => HistoryRange.Day,
        };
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
        if (_closed) return;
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
        TabHistory.Content = Lang.T("ui.tab_history");
        TabRemote.Content = Lang.T("ui.tab_iphone");
        TabSettings.Content = Lang.T("ui.tab_settings");
        Home.ApplyTexts();
        Perf.ApplyTexts();
        HistoryView.ApplyTexts();
        RemoteView.ApplyTexts();
        RefreshRemote();
        RefreshSettings();
        ApplyBarLayout();   // the labels of the bar are measured when it is built
        _widget.ApplyTexts();   // and the ones of the widget
        OnModeChanged();
        OnSnapshot(_monitor.Latest);
    }

    /// <summary>
    /// A theme was chosen: it is saved, and the program starts again to draw everything with it (like the PowerShell version: the colors are given to
    /// every screen when it is built). The window comes back on the Settings tab, as far down as it was.
    /// </summary>
    private void SetTheme(string choice)
    {
        choice = AppTheme.Normalize(choice);
        if (_themeRestarting || choice == _themeChoice) return;
        _themeChoice = choice;
        _themeRestarting = true;
        SaveSetting(AppTheme.ConfigKey, choice);
        SettingsView.ShowThemeRestart();   // the box is locked and the line under it says that the program restarts
        AppLog.Info("theme: " + choice + " chosen, the program restarts to apply it");
        _ = RestartForThemeAsync(choice);
    }

    private async Task RestartForThemeAsync(string choice)
    {
        try
        {
            await Task.Delay(600);   // long enough to see the line "restarting..."
            if (_closed) return;
            if (StartAgain(choice, SettingsView.ScrollOffset))
            {
                Quit();
                return;
            }
            // the new choice is saved: the next start will have it
            _themeRestarting = false;
            SettingsView.LoadTheme(_themeChoice);
            RefreshSettings();
        }
        catch (Exception ex)
        {
            AppLog.Error("restart for the theme", ex);
        }
    }

    /// <summary>
    /// Starts this program again. It waits for this one to end first (--after: this one holds the "one at a time" lock until then).
    /// The command line is kept (so a test that started with --demo --size ... comes back the same), except the start hidden near the clock:
    /// the window is open, so it comes back open, on the Settings tab.
    /// </summary>
    private static bool StartAgain(string theme, double scroll)
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return false;
            var info = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory };
            string[] own = Environment.GetCommandLineArgs().Skip(1).ToArray();
            for (int i = 0; i < own.Length; i++)
            {
                string word = own[i].ToLowerInvariant();
                if (word == "tray" || word == "--tray" || word == "--welcome" || word == "--toast") continue;
                if (word == "--after" || word == "--theme" || word == "--tab" || word == "--scroll")
                {
                    i++;   // its value comes next
                    continue;
                }
                if (word.StartsWith("--after=", StringComparison.Ordinal) || word.StartsWith("--theme=", StringComparison.Ordinal)
                    || word.StartsWith("--tab=", StringComparison.Ordinal) || word.StartsWith("--scroll=", StringComparison.Ordinal)) continue;
                info.ArgumentList.Add(own[i]);
            }
            info.ArgumentList.Add("--after");
            info.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            info.ArgumentList.Add("--theme");
            info.ArgumentList.Add(theme);
            info.ArgumentList.Add("--tab");
            info.ArgumentList.Add("settings");
            if (scroll > 1)
            {
                info.ArgumentList.Add("--scroll");
                info.ArgumentList.Add(Math.Round(scroll).ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            info.ArgumentList.Add("--no-welcome");
            using Process? started = Process.Start(info);
            AppLog.Info("restart: started " + (started != null ? "process " + started.Id : "nothing"));
            return started != null;
        }
        catch (Exception ex)
        {
            AppLog.Error("restart", ex);
            return false;
        }
    }

    private List<TrayMenuItem> BuildTrayMenu()
    {
        bool local = _mode.Mode == NetMode.Local;
        bool free = !_mode.Busy;
        List<TrayMenuItem> timed = BuildTimedCutItems(free, local);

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
            new() { Text = Lang.T("menu.bar"), Children = BuildBarItems() },
            new() { Text = Lang.T("menu.widget_menu"), Children = BuildWidgetItems() },
            new() { Text = Lang.T("menu.language"), Children = languages },
            new() { Id = (int)Cmd.History, Text = Lang.T("menu.history") },
            new() { Id = (int)Cmd.Remote, Text = Lang.T("menu.iphone") },
            new() { Id = (int)Cmd.Settings, Text = Lang.T("menu.settings") },
            new() { Id = (int)Cmd.Wizard, Text = Lang.T("menu.wizard") },
            new() { Id = (int)Cmd.Autostart, Text = Lang.T("menu.auto"), Checked = AutostartOn() },
            new() { Id = (int)Cmd.OpenLog, Text = Lang.T("menu.log") },
            TrayMenuItem.Line(),
            new() { Id = (int)Cmd.Quit, Text = Lang.T("menu.quit") },
        };
    }

    private List<TrayMenuItem> BuildTimedCutItems(bool free, bool local)
    {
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
        return timed;
    }

    /// <summary>The choices about the floating bar: the sub-menu near the clock and the end of the menu of the bar itself.</summary>
    private List<TrayMenuItem> BuildBarItems()
    {
        var content = new List<TrayMenuItem>
        {
            new() { Id = (int)Cmd.BarMini, Text = Lang.T("items.mini"), Checked = _barSettings.Items.SequenceEqual(BarSettings.MiniItems) },
            new() { Id = (int)Cmd.BarFull, Text = Lang.T("items.full"), Checked = _barSettings.Items.Count == BarSettings.AllItems.Count },
            TrayMenuItem.Line(),
        };
        foreach (BarItem item in BarSettings.AllItems)
        {
            content.Add(new TrayMenuItem { Id = (int)Cmd.BarItemBase + (int)item, Text = Lang.T("items." + BarSettings.KeyOf(item)), Checked = _barSettings.Has(item) });
        }

        double scale = _barSettings.Scale;
        var sizes = new List<TrayMenuItem>
        {
            new() { Id = (int)Cmd.BarSmall, Text = Lang.T("menu.small"), Checked = Math.Abs(scale - SmallScale) < 0.02, Enabled = !_barSettings.Dock },
            new() { Id = (int)Cmd.BarNormal, Text = Lang.T("menu.normal"), Checked = Math.Abs(scale - NormalScale) < 0.02, Enabled = !_barSettings.Dock },
            new() { Id = (int)Cmd.BarBig, Text = Lang.T("menu.big"), Checked = Math.Abs(scale - BigScale) < 0.02, Enabled = !_barSettings.Dock },
        };

        return new List<TrayMenuItem>
        {
            new() { Id = (int)Cmd.BarShow, Text = Lang.T("menu.bar_show"), Checked = _barSettings.BarVisible },
            new() { Id = (int)Cmd.BarCompact, Text = Lang.T("menu.compact"), Checked = _barSettings.Compact },
            new() { Id = (int)Cmd.BarTop, Text = Lang.T("menu.top"), Checked = _barSettings.Top, Enabled = !_barSettings.Dock },
            new() { Id = (int)Cmd.BarDock, Text = Lang.T("menu.dock"), Checked = _barSettings.Dock },
            new() { Text = Lang.T("menu.items"), Children = content },
            new() { Text = Lang.T("menu.size"), Children = sizes },
            new() { Id = (int)Cmd.BarReset, Text = Lang.T("menu.reset") },
        };
    }

    /// <summary>The menu of a right click on the bar itself.</summary>
    private List<TrayMenuItem> BuildBarMenu()
    {
        bool local = _mode.Mode == NetMode.Local;
        bool free = !_mode.Busy;
        var menu = new List<TrayMenuItem>
        {
            new() { Id = (int)Cmd.Open, Text = Lang.T("menu.open") },
            TrayMenuItem.Line(),
            new() { Id = (int)Cmd.Toggle, Text = Lang.T(local ? "menu.restore" : "menu.cut"), Enabled = free },
            new() { Text = Lang.T("menu.cut_timed"), Children = BuildTimedCutItems(free, local) },
            TrayMenuItem.Line(),
        };
        menu.AddRange(BuildBarItems());
        menu.Add(new TrayMenuItem { Text = Lang.T("menu.widget_menu"), Children = BuildWidgetItems() });
        menu.Add(TrayMenuItem.Line());
        menu.Add(new TrayMenuItem { Id = (int)Cmd.History, Text = Lang.T("menu.history") });
        menu.Add(new TrayMenuItem { Id = (int)Cmd.Remote, Text = Lang.T("menu.iphone") });
        menu.Add(new TrayMenuItem { Id = (int)Cmd.Settings, Text = Lang.T("menu.settings") });
        menu.Add(new TrayMenuItem { Id = (int)Cmd.Quit, Text = Lang.T("menu.quit") });
        return menu;
    }

    private void OnBarMenu(int x, int y) => ShowFloatingMenu(BuildBarMenu, x, y, "bar menu");

    /// <summary>The menu of a right click on the bar or on the widget, where the mouse is: upwards when that window is in the lower half of its screen.</summary>
    private void ShowFloatingMenu(Func<List<TrayMenuItem>> build, int x, int y, string what)
    {
        try
        {
            DisplayArea area = DisplayArea.GetFromPoint(new PointInt32(x, y), DisplayAreaFallback.Nearest);
            bool above = y > area.OuterBounds.Y + area.OuterBounds.Height / 2;
            _tray.ShowMenuAt(build(), x, y, above);
        }
        catch (Exception ex) { AppLog.Error(what, ex); }
    }

    private void OnTrayCommand(int id)
    {
        if (id >= (int)Cmd.BarItemBase)
        {
            int index = id - (int)Cmd.BarItemBase;
            if (index >= 0 && index < BarSettings.AllItems.Count) ToggleBarItem(BarSettings.AllItems[index]);
            return;
        }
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
            case Cmd.History:
                ShowMain();
                ShowTab(Tab.History);
                break;
            case Cmd.Remote:
                ShowMain();
                ShowTab(Tab.Remote);
                break;
            case Cmd.Settings:
                ShowMain();
                ShowTab(Tab.Settings);
                break;
            case Cmd.Wizard: _ = ShowWelcomeAsync(); break;
            case Cmd.Autostart: _ = SetAutostartAsync(!AutostartOn()); break;
            case Cmd.OpenLog: OpenLog(); break;
            case Cmd.Quit: Quit(); break;
            case Cmd.BarShow: SetBarShown(!_barSettings.BarVisible); break;
            case Cmd.BarCompact: SetBarCompact(!_barSettings.Compact); break;
            case Cmd.BarTop: SetBarTop(!_barSettings.Top); break;
            case Cmd.BarDock: SetBarDock(!_barSettings.Dock); break;
            case Cmd.BarSmall: SetBarScale(SmallScale); break;
            case Cmd.BarNormal: SetBarScale(NormalScale); break;
            case Cmd.BarBig: SetBarScale(BigScale); break;
            case Cmd.BarReset: ResetBar(); break;
            case Cmd.BarMini: SetBarItems(BarSettings.MiniItems); break;
            case Cmd.BarFull: SetBarItems(BarSettings.AllItems); break;
            case Cmd.WidgetShow: SetWidgetShown(!_barSettings.WidgetVisible); break;
            case Cmd.WidgetTop: SetWidgetTop(!_barSettings.WidgetTop); break;
            case Cmd.WidgetSmall: SetWidgetScale(SmallScale); break;
            case Cmd.WidgetNormal: SetWidgetScale(NormalScale); break;
            case Cmd.WidgetBig: SetWidgetScale(BigScale); break;
            case Cmd.WidgetReset: ResetWidget(); break;
        }
    }

    private void UpdateBar(MonitorSnapshot s)
    {
        _bar.Update(s, _mode.Mode == NetMode.Local, _mode.Busy);
    }

    /// <summary>The measures are slow only while nothing is drawn: no window, no bar.</summary>
    private void UpdateSlow()
    {
        _monitor.Slow = !AppWindow.IsVisible && !_bar.IsShown && !_widget.IsShown;
    }

    /// <summary>Once a second: the bar stays in front, and steps aside while a game or a film uses the whole screen.</summary>
    private void KeepBar()
    {
        try
        {
            _bar.Keep();
            _widget.Keep();
            if (_options.Demo) return;   // the screenshots must always show the bar
            bool full = Native.FullScreenAppRunning();
            if (full == _fullScreen) return;
            _fullScreen = full;
            AppLog.Info("full screen application: " + (full ? "the bar steps aside" : "the bar comes back"));
            _bar.SetSuppressed(full);
            _widget.SetSuppressed(full);
        }
        catch (Exception ex) { AppLog.Error("keep bar", ex); }
    }

    private void SaveBar()
    {
        _barSettings.Save(_config);
        SaveConfig();
        SettingsView.LoadBar(_barSettings);
    }

    private void ApplyBarLayout()
    {
        _bar.ApplyLayout(_barSettings.Items, _barSettings.Compact);
        UpdateBar(_monitor.Latest);
    }

    private void SetBarShown(bool shown)
    {
        _barSettings.BarVisible = shown;
        _bar.SetWanted(shown);
        SaveBar();
    }

    private void SetBarCompact(bool compact)
    {
        _barSettings.Compact = compact;
        ApplyBarLayout();
        SaveBar();
    }

    private void SetBarTop(bool top)
    {
        _barSettings.Top = top;
        _bar.Top = top;
        SaveBar();
    }

    private void SetBarScale(double scale)
    {
        _barSettings.Scale = BarSettings.ClampScale(scale);
        if (!_barSettings.Dock) _bar.Scale = _barSettings.Scale;   // built into the taskbar, its height decides: the choice is kept for later
        RememberBarPlace();
        SaveBar();
    }

    /// <summary>Built into the taskbar (next to the clock, as high as it) or free again, with the size and the place it had.</summary>
    private void SetBarDock(bool on)
    {
        if (_barSettings.Dock == on)
        {
            SettingsView.LoadBar(_barSettings);
            return;
        }
        _barSettings.Dock = on;
        _bar.Dock = on;
        if (!on)
        {
            _bar.Scale = _barSettings.Scale;
            _bar.PlaceAt(_barSettings.X, _barSettings.Y);
        }
        SaveBar();
    }

    private void SetBarItems(IEnumerable<BarItem> items)
    {
        if (!_barSettings.SetItems(items))
        {
            SettingsView.LoadBar(_barSettings);   // never an empty bar: the box that was cleared comes back
            return;
        }
        ApplyBarLayout();
        SaveBar();
    }

    private void ToggleBarItem(BarItem item)
    {
        List<BarItem> items = _barSettings.Items.ToList();
        if (!items.Remove(item)) items.Add(item);
        SetBarItems(items);
    }

    private void ResetBar()
    {
        if (_barSettings.Dock)
        {
            _barSettings.Dock = false;
            _bar.Dock = false;
            _bar.Scale = _barSettings.Scale;
        }
        _barSettings.X = null;
        _barSettings.Y = null;
        _bar.PlaceDefault();
        SaveBar();
    }

    /// <summary>The bar was dragged: its place is kept for the next start.</summary>
    private void OnBarMoved()
    {
        if (_barSettings.Dock) return;   // the place belongs to the taskbar; the free place is kept for later
        RememberBarPlace(true);
        SaveBar();
    }

    /// <summary>Ctrl + wheel on the bar.</summary>
    private void OnBarScaleChanged()
    {
        _barSettings.Scale = _bar.Scale;
        RememberBarPlace();
        SaveBar();
    }

    /// <summary>The place is saved once the bar has been moved (or when a size change moved it); until then it is the default one, worked out again at each start.</summary>
    private void RememberBarPlace(bool force = false)
    {
        if (_barSettings.Dock) return;
        if (!force && _barSettings.X == null) return;
        PointInt32 at = _bar.Position;
        _barSettings.X = at.X;
        _barSettings.Y = at.Y;
    }

    private bool AutostartOn() => _options.Demo ? _demoAutostart : Autostart.IsEnabled();

    private void RefreshSettings()
    {
        SettingsView.Load(_config.Get("Lang"), AutostartOn(), _alerts.SpeedLimitMbps, _alerts.CutMinutes);
        SettingsView.LoadTheme(_themeChoice);
        SettingsView.LoadBar(_barSettings);
        SettingsView.LoadWidget(_barSettings);
        SettingsView.LoadCumul(_appTotals.Recording);
        ShowHotkeySettings();
        SettingsView.LoadAbout(AppInfo.FullVersion, AppVersion.TryParse(AppInfo.FullVersion, out AppVersion? mine) && mine.IsPreRelease, _config.GetBool("UpdCheck", false));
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
            ShowAlert(a, s, text);
        }
    }

    private static void OpenLog()
    {
        try { Process.Start(new ProcessStartInfo(AppLog.FilePath) { UseShellExecute = true }); }
        catch (Exception ex) { AppLog.Error("open log", ex); }
    }
}
