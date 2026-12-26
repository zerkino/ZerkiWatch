using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using ZerkiWatch.Bar;
using ZerkiWatch.Core.Bar;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Monitoring;
using ZerkiWatch.Core.Platform;
using ZerkiWatch.Core.Theme;

namespace ZerkiWatch;

/// <summary>Where the check for updates stands (shown in the About card).</summary>
public enum UpdateStatus
{
    None,
    Checking,
    UpToDate,
    Newer,
    Offline,
}

/// <summary>
/// The Settings tab: floating bar, desktop widget, language, start with Windows, totals per program, alerts, the disks that are shown, the keyboard shortcut and the About card
/// (version, check for updates). Every change is reported by an event and applied at once.
/// </summary>
public sealed partial class SettingsPage : UserControl
{
    private static readonly int[] SpeedPresets = { 10, 25, 50, 100, 250, 500, 1000 };
    private static readonly int[] CutPresets = { 5, 15, 30, 60, 120, 240 };
    private static readonly double[] SizePresets = { 0.85, 1.0, 1.25 };

    private bool _loading;
    private string _langWanted = "";
    private string _themeWanted = AppTheme.Default;
    private bool _themeRestarting;
    private int _speed;
    private int _cut;
    private string _driveSig = "";
    private IReadOnlyList<DriveEntry> _drives = Array.Empty<DriveEntry>();
    private readonly Dictionary<BarItem, CheckBox> _barBoxes = new();
    private BarSettings? _bar;
    private BarView? _preview;
    private string _barSig = "";
    private WidgetView? _widgetPreview;
    private string _widgetSig = "";
    private MonitorSnapshot? _lastSnapshot;
    private bool _previewLocal;
    private bool _previewBusy;
    private double _pendingScroll;
    private string _hotkeyTaken = "";   // the combination that another program already holds ("" = none is in the way)
    private string _aboutVersion = "";
    private bool _aboutPreview;
    private UpdateStatus _updateStatus = UpdateStatus.None;
    private string _updateTag = "";

    /// <summary>The chosen language code, "" for automatic.</summary>
    public event Action<string>? LanguageChosen;

    /// <summary>A theme was chosen: one of the words of <see cref="AppTheme.Choices"/> ("auto", "light", "dark"...).</summary>
    public event Action<string>? ThemeChosen;

    public event Action<bool>? AutostartChanged;

    /// <summary>Mbps, 0 = off.</summary>
    public event Action<int>? AlertSpeedChanged;

    /// <summary>Minutes, 0 = off.</summary>
    public event Action<int>? AlertCutChanged;

    /// <summary>The button that shows an example of the alert notice.</summary>
    public event Action? AlertTestRequested;

    /// <summary>The letters of the disks to show ("C:").</summary>
    public event Action<IReadOnlyList<string>>? DisksChanged;

    public event Action<bool>? BarShownChanged;

    public event Action<bool>? BarCompactChanged;

    public event Action<bool>? BarTopChanged;

    /// <summary>The bar is built into the taskbar (or free again).</summary>
    public event Action<bool>? BarDockChanged;

    /// <summary>One of the three sizes was chosen (0.85, 1 or 1.25).</summary>
    public event Action<double>? BarScaleChosen;

    /// <summary>The indicators of the bar (never empty).</summary>
    public event Action<IReadOnlyList<BarItem>>? BarItemsChanged;

    public event Action? BarResetRequested;

    public event Action<bool>? WidgetShownChanged;

    public event Action<bool>? WidgetTopChanged;

    /// <summary>One of the three sizes of the widget was chosen (0.85, 1 or 1.25).</summary>
    public event Action<double>? WidgetScaleChosen;

    public event Action? WidgetResetRequested;

    /// <summary>The totals per program, day after day (on or off).</summary>
    public event Action<bool>? CumulChanged;

    /// <summary>The keyboard shortcut was turned on or off.</summary>
    public event Action<bool>? HotkeyEnabledChanged;

    /// <summary>A combination was chosen (the name of a <see cref="HotkeyChoice"/>).</summary>
    public event Action<string>? HotkeyChosen;

    public event Action? UpdateCheckRequested;

    /// <summary>The button that opens the page of the newer version.</summary>
    public event Action? DownloadRequested;

    /// <summary>The link to the page of the project.</summary>
    public event Action? ProjectRequested;

    /// <summary>The check for updates at the start was turned on or off.</summary>
    public event Action<bool>? UpdateOnStartChanged;

    public SettingsPage()
    {
        InitializeComponent();
        LangBox.SelectionChanged += (_, _) =>
        {
            if (_loading || LangBox.SelectedIndex < 0) return;
            string code = LangBox.SelectedIndex == 0 ? "" : Lang.Db.Codes.ElementAt(LangBox.SelectedIndex - 1);
            // the language change rebuilds this very list: do it after the click is over
            Later(() => LanguageChosen?.Invoke(code));
        };
        ThemeBox.SelectionChanged += (_, _) =>
        {
            int at = ThemeBox.SelectedIndex;
            if (_loading || at < 0 || at >= AppTheme.Choices.Count) return;
            string choice = AppTheme.Choices[at];
            Later(() => ThemeChosen?.Invoke(choice));   // the choice restarts the program: after the click is over
        };
        AutoSwitch.Toggled += (_, _) =>
        {
            if (!_loading) AutostartChanged?.Invoke(AutoSwitch.IsOn);
        };
        BarShowSwitch.Toggled += (_, _) =>
        {
            if (!_loading) BarShownChanged?.Invoke(BarShowSwitch.IsOn);
        };
        BarCompactSwitch.Toggled += (_, _) =>
        {
            if (!_loading) BarCompactChanged?.Invoke(BarCompactSwitch.IsOn);
        };
        BarTopSwitch.Toggled += (_, _) =>
        {
            if (!_loading) BarTopChanged?.Invoke(BarTopSwitch.IsOn);
        };
        BarDockSwitch.Toggled += (_, _) =>
        {
            if (!_loading) BarDockChanged?.Invoke(BarDockSwitch.IsOn);
        };
        BarSizeBox.SelectionChanged += (_, _) =>
        {
            int at = BarSizeBox.SelectedIndex;
            if (_loading || at < 0 || at >= SizePresets.Length) return;
            double scale = SizePresets[at];
            Later(() => BarScaleChosen?.Invoke(scale));   // the box is rebuilt by the answer: after the click is over
        };
        BarResetButton.Click += (_, _) => BarResetRequested?.Invoke();
        WidgetShowSwitch.Toggled += (_, _) =>
        {
            if (!_loading) WidgetShownChanged?.Invoke(WidgetShowSwitch.IsOn);
        };
        WidgetTopSwitch.Toggled += (_, _) =>
        {
            if (!_loading) WidgetTopChanged?.Invoke(WidgetTopSwitch.IsOn);
        };
        WidgetSizeBox.SelectionChanged += (_, _) =>
        {
            int at = WidgetSizeBox.SelectedIndex;
            if (_loading || at < 0 || at >= SizePresets.Length) return;
            double scale = SizePresets[at];
            Later(() => WidgetScaleChosen?.Invoke(scale));   // the box is rebuilt by the answer: after the click is over
        };
        WidgetResetButton.Click += (_, _) => WidgetResetRequested?.Invoke();
        AlertTestButton.Click += (_, _) => AlertTestRequested?.Invoke();
        CumulSwitch.Toggled += (_, _) =>
        {
            if (!_loading) CumulChanged?.Invoke(CumulSwitch.IsOn);
        };
        foreach (HotkeyChoice choice in HotkeyChoice.All) HotkeyBox.Items.Add(choice.Text);
        HotkeySwitch.Toggled += (_, _) =>
        {
            HotkeyBox.IsEnabled = HotkeySwitch.IsOn;
            if (_loading) return;
            ShowHotkeyWarning();
            HotkeyEnabledChanged?.Invoke(HotkeySwitch.IsOn);
        };
        HotkeyBox.SelectionChanged += (_, _) =>
        {
            int at = HotkeyBox.SelectedIndex;
            if (_loading || at < 0 || at >= HotkeyChoice.All.Count) return;
            string id = HotkeyChoice.All[at].Id;
            Later(() => HotkeyChosen?.Invoke(id));   // the answer fills this box again: after the click is over
        };
        AboutGitHub.Click += (_, _) => ProjectRequested?.Invoke();
        UpdateCheckButton.Click += (_, _) => UpdateCheckRequested?.Invoke();
        UpdateDownloadButton.Click += (_, _) => DownloadRequested?.Invoke();
        UpdateStartSwitch.Toggled += (_, _) =>
        {
            if (!_loading) UpdateOnStartChanged?.Invoke(UpdateStartSwitch.IsOn);
        };
        int column = 0;
        foreach (BarItem item in BarSettings.AllItems)
        {
            var box = new CheckBox { Tag = item, MinWidth = 0 };
            box.Checked += OnBarItemToggled;
            box.Unchecked += OnBarItemToggled;
            Grid.SetColumn(box, column % 4);
            Grid.SetRow(box, column / 4);
            BarItemChecks.Children.Add(box);
            _barBoxes[item] = box;
            column++;
        }
        AlertSpeedSwitch.Toggled += (_, _) =>
        {
            AlertSpeedBox.IsEnabled = AlertSpeedSwitch.IsOn;
            if (!_loading) RaiseSpeed();
        };
        AlertSpeedBox.SelectionChanged += (_, _) =>
        {
            if (!_loading && AlertSpeedSwitch.IsOn) RaiseSpeed();
        };
        AlertCutSwitch.Toggled += (_, _) =>
        {
            AlertCutBox.IsEnabled = AlertCutSwitch.IsOn;
            if (!_loading) RaiseCut();
        };
        AlertCutBox.SelectionChanged += (_, _) =>
        {
            if (!_loading && AlertCutSwitch.IsOn) RaiseCut();
        };
        ApplyTexts();
    }

    /// <summary>Done once the click is over. An error is written in the log: one thrown from a queued call would end the program.</summary>
    private void Later(Action action)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            try { action(); }
            catch (Exception ex) { ZerkiWatch.Core.Diagnostics.AppLog.Error("settings", ex); }
        });
    }

    private void RaiseSpeed()
    {
        int v = AlertSpeedSwitch.IsOn && AlertSpeedBox.SelectedIndex >= 0 ? SpeedPresets[AlertSpeedBox.SelectedIndex] : 0;
        _speed = v;
        AlertSpeedChanged?.Invoke(v);
    }

    private void RaiseCut()
    {
        int v = AlertCutSwitch.IsOn && AlertCutBox.SelectedIndex >= 0 ? CutPresets[AlertCutBox.SelectedIndex] : 0;
        _cut = v;
        AlertCutChanged?.Invoke(v);
    }

    /// <summary>Puts the current values into the controls (without raising any event).</summary>
    public void Load(string langWanted, bool autostart, int speed, int cut)
    {
        _langWanted = langWanted;
        _speed = speed;
        _cut = cut;
        ApplyTexts();
        _loading = true;
        try
        {
            AutoSwitch.IsOn = autostart;
            AlertSpeedSwitch.IsOn = speed > 0;
            AlertSpeedBox.IsEnabled = speed > 0;
            AlertCutSwitch.IsOn = cut > 0;
            AlertCutBox.IsEnabled = cut > 0;
        }
        finally { _loading = false; }
    }

    /// <summary>The theme as it is now: one of the words of <see cref="AppTheme.Choices"/> (without raising any event).</summary>
    public void LoadTheme(string choice)
    {
        _themeWanted = choice;
        bool before = _loading;
        _loading = true;
        try
        {
            FillThemes();
            ThemeBox.IsEnabled = !_themeRestarting;
            ThemeHint.Text = Lang.T(_themeRestarting ? "bal.theme_restart" : "set.theme_hint");
        }
        finally { _loading = before; }
    }

    /// <summary>The choice was made: the box is locked and the line under it says that the program restarts.</summary>
    public void ShowThemeRestart()
    {
        _themeRestarting = true;
        ThemeBox.IsEnabled = false;
        ThemeHint.Text = Lang.T("bal.theme_restart");
    }

    /// <summary>How far the page is scrolled down, in layout units (the program comes back to the same place after a restart).</summary>
    public double ScrollOffset => Scroller.VerticalOffset;

    private void FillThemes()
    {
        ThemeBox.Items.Clear();
        int at = 0;
        for (int i = 0; i < AppTheme.Choices.Count; i++)
        {
            ThemeBox.Items.Add(Lang.T(AppTheme.TextKey(AppTheme.Choices[i])));
            if (AppTheme.Choices[i] == _themeWanted) at = i;
        }
        ThemeBox.SelectedIndex = at;
    }

    /// <summary>Scrolls the page down (for the screenshots of the lower cards): done as soon as the page has been laid out.</summary>
    public void ScrollTo(double offset)
    {
        _pendingScroll = offset;
        Scroller.LayoutUpdated -= OnScrollLayout;
        Scroller.LayoutUpdated += OnScrollLayout;
    }

    private void OnScrollLayout(object? sender, object e)
    {
        if (_pendingScroll <= 0 || Scroller.ScrollableHeight <= 0) return;   // not laid out yet
        Scroller.ChangeView(null, Math.Min(_pendingScroll, Scroller.ScrollableHeight), null, true);
        _pendingScroll = 0;
        Scroller.LayoutUpdated -= OnScrollLayout;
    }

    /// <summary>The totals per program as they are now (without raising any event).</summary>
    public void LoadCumul(bool on)
    {
        bool before = _loading;
        _loading = true;
        try { CumulSwitch.IsOn = on; }
        finally { _loading = before; }
    }

    /// <summary>
    /// The keyboard shortcut as it is now (without raising any event). <paramref name="takenName"/>: the combination that another program already holds,
    /// "" when nothing is in the way.
    /// </summary>
    public void LoadHotkey(bool on, string id, string takenName)
    {
        _hotkeyTaken = takenName;
        bool before = _loading;
        _loading = true;
        try
        {
            HotkeySwitch.IsOn = on;
            HotkeyBox.IsEnabled = on;
            int at = 0;
            for (int i = 0; i < HotkeyChoice.All.Count; i++)
            {
                if (HotkeyChoice.All[i].Id == id) at = i;
            }
            if (HotkeyBox.SelectedIndex != at) HotkeyBox.SelectedIndex = at;
            ShowHotkeyWarning();
        }
        finally { _loading = before; }
    }

    private void ShowHotkeyWarning()
    {
        bool taken = _hotkeyTaken.Length > 0 && HotkeySwitch.IsOn;
        HotkeyWarning.Visibility = taken ? Visibility.Visible : Visibility.Collapsed;
        HotkeyWarning.Text = taken ? Lang.Tf("set.hotkey_taken", _hotkeyTaken) : "";
    }

    /// <summary>The About card: the version of the program, whether it is a preview, and whether the check for updates runs at the start.</summary>
    public void LoadAbout(string version, bool preview, bool checkAtStart)
    {
        _aboutVersion = version;
        _aboutPreview = preview;
        bool before = _loading;
        _loading = true;
        try
        {
            UpdateStartSwitch.IsOn = checkAtStart;
            ShowAbout();
        }
        finally { _loading = before; }
    }

    private void ShowAbout()
    {
        AboutTitle.Text = Lang.T("about.title");
        AboutVersion.Text = _aboutVersion.Length > 0 ? "ZerkiWatch   ·   " + Lang.Tf("about.version", _aboutVersion) : "ZerkiWatch";
        AboutFree.Text = Lang.T("about.free");
        AboutPreview.Text = Lang.T("about.preview");
        AboutPreview.Visibility = _aboutPreview ? Visibility.Visible : Visibility.Collapsed;
        AboutGitHub.Content = Lang.T("about.github");
        UpdateDownloadButton.Content = Lang.T("about.download");
        UpdateStartLabel.Text = Lang.T("about.startup");
        ShowUpdate(_updateStatus, _updateTag);
    }

    /// <summary>The state of the check for updates: the button, the line under it (green = up to date, amber = a newer version) and the button of the download page.</summary>
    public void ShowUpdate(UpdateStatus status, string tag)
    {
        _updateStatus = status;
        _updateTag = tag;
        UpdateCheckButton.IsEnabled = status != UpdateStatus.Checking;
        UpdateCheckButton.Content = Lang.T(status == UpdateStatus.Checking ? "about.checking" : "about.check");
        UpdateDownloadButton.Visibility = status == UpdateStatus.Newer ? Visibility.Visible : Visibility.Collapsed;
        string text = status switch
        {
            UpdateStatus.UpToDate => Lang.T("about.uptodate"),
            UpdateStatus.Newer => Lang.Tf("about.newer", tag),
            UpdateStatus.Offline => Lang.T("about.offline"),
            _ => "",
        };
        UpdateStatusText.Text = text;
        UpdateStatusText.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateStatusText.Foreground = Palette.Brush(status == UpdateStatus.Newer ? "ZwAmber" : status == UpdateStatus.UpToDate ? "ZwGreen" : "ZwMuted");
    }

    /// <summary>Start with Windows as it really is now (a change made from the menu near the clock, or one that failed).</summary>
    public void ShowAutostart(bool on)
    {
        _loading = true;
        try { AutoSwitch.IsOn = on; }
        finally { _loading = false; }
    }

    public void ApplyTexts()
    {
        _loading = true;
        try
        {
            GeneralTitle.Text = Lang.T("set.general");
            AlertsTitle.Text = Lang.T("set.alerts");
            DisksTitle.Text = Lang.T("menu.disks");
            LangLabel.Text = Lang.T("menu.language");
            ThemeLabel.Text = Lang.T("set.theme");
            ThemeHint.Text = Lang.T(_themeRestarting ? "bal.theme_restart" : "set.theme_hint");
            AutoLabel.Text = Lang.T("menu.auto");
            CumulLabel.Text = Lang.T("menu.cumul");
            CumulHint.Text = Lang.T("set.cumul_hint");
            HotkeyTitle.Text = Lang.T("menu.hotkey");
            HotkeyEnableLabel.Text = Lang.T("menu.hotkey_enable");
            HotkeyComboLabel.Text = Lang.T("set.hotkey_combo");
            HotkeyHint.Text = Lang.T("set.hotkey_hint");
            ShowHotkeyWarning();
            ShowAbout();
            AlertSpeedLabel.Text = Lang.T("set.alert_speed");
            AlertCutLabel.Text = Lang.T("set.alert_cut");
            AlertTestButton.Content = Lang.T("set.alert_test");
            NoDisks.Text = Lang.T("menu.nodisks");
            BarTitle.Text = Lang.T("menu.bar");
            BarShowLabel.Text = Lang.T("menu.bar_show");
            BarCompactLabel.Text = Lang.T("menu.compact");
            BarTopLabel.Text = Lang.T("menu.top");
            BarDockLabel.Text = Lang.T("menu.dock");
            BarDockHint.Text = Lang.T("set.dock_hint");
            BarSizeLabel.Text = Lang.T("menu.size");
            BarResetButton.Content = Lang.T("menu.reset");
            BarItemsLabel.Text = Lang.T("menu.items");
            BarHint.Text = Lang.T("set.bar_hint");
            WidgetTitle.Text = Lang.T("menu.widget_menu");
            WidgetShowLabel.Text = Lang.T("menu.widget_show");
            WidgetTopLabel.Text = Lang.T("menu.widget_top");
            WidgetSizeLabel.Text = Lang.T("menu.widget_size");
            WidgetResetButton.Content = Lang.T("menu.widget_reset");
            WidgetHint.Text = Lang.T("set.widget_hint");
            foreach (KeyValuePair<BarItem, CheckBox> pair in _barBoxes) pair.Value.Content = Lang.T("items." + BarSettings.KeyOf(pair.Key));
            if (_bar != null)
            {
                FillSizes(BarSizeBox, _bar.Scale);
                FillSizes(WidgetSizeBox, _bar.WidgetScale);
                RebuildPreview();
                RebuildWidgetPreview();
            }

            LangBox.Items.Clear();
            LangBox.Items.Add(Lang.T("menu.lang_auto"));
            foreach (string code in Lang.Db.Codes) LangBox.Items.Add(Lang.Db.NameOf(code));
            int at = _langWanted.Length == 0 ? 0 : Lang.Db.Codes.ToList().IndexOf(_langWanted) + 1;
            LangBox.SelectedIndex = Math.Max(0, at);
            FillThemes();

            FillPresets(AlertSpeedBox, SpeedPresets, "Mbps", _speed > 0 ? _speed : 50);
            FillPresets(AlertCutBox, CutPresets, Lang.T("set.min"), _cut > 0 ? _cut : 30);
            _driveSig = "";   // the disk names are written again with the new language
            NameControls();
        }
        finally { _loading = false; }
    }

    /// <summary>
    /// What a screen reader says for each switch and box: the text next to it. (The label is a TextBlock beside the control, which Windows does not link to it by itself;
    /// the automatic tests also find the controls by this name.)
    /// </summary>
    private void NameControls()
    {
        AutomationProperties.SetName(LangBox, LangLabel.Text);
        AutomationProperties.SetName(ThemeBox, ThemeLabel.Text);
        AutomationProperties.SetName(AutoSwitch, AutoLabel.Text);
        AutomationProperties.SetName(CumulSwitch, CumulLabel.Text);
        AutomationProperties.SetName(HotkeySwitch, HotkeyEnableLabel.Text);
        AutomationProperties.SetName(HotkeyBox, HotkeyComboLabel.Text);
        AutomationProperties.SetName(BarShowSwitch, BarShowLabel.Text);
        AutomationProperties.SetName(BarCompactSwitch, BarCompactLabel.Text);
        AutomationProperties.SetName(BarTopSwitch, BarTopLabel.Text);
        AutomationProperties.SetName(BarDockSwitch, BarDockLabel.Text);
        AutomationProperties.SetName(BarSizeBox, BarSizeLabel.Text);
        AutomationProperties.SetName(WidgetShowSwitch, WidgetShowLabel.Text);
        AutomationProperties.SetName(WidgetTopSwitch, WidgetTopLabel.Text);
        AutomationProperties.SetName(WidgetSizeBox, WidgetSizeLabel.Text);
        AutomationProperties.SetName(AlertSpeedSwitch, AlertSpeedLabel.Text);
        AutomationProperties.SetName(AlertSpeedBox, AlertSpeedLabel.Text);
        AutomationProperties.SetName(AlertCutSwitch, AlertCutLabel.Text);
        AutomationProperties.SetName(AlertCutBox, AlertCutLabel.Text);
        AutomationProperties.SetName(UpdateStartSwitch, UpdateStartLabel.Text);
    }

    /// <summary>Puts the current choices of the floating bar into the controls (without raising any event).</summary>
    public void LoadBar(BarSettings settings)
    {
        _bar = settings;
        bool before = _loading;
        _loading = true;
        try
        {
            BarShowSwitch.IsOn = settings.BarVisible;
            BarCompactSwitch.IsOn = settings.Compact;
            BarTopSwitch.IsOn = settings.Top;
            BarDockSwitch.IsOn = settings.Dock;
            BarDockHint.Visibility = settings.Dock ? Visibility.Visible : Visibility.Collapsed;
            BarSizeBox.IsEnabled = !settings.Dock;   // built into the taskbar, its height decides the size
            BarTopSwitch.IsEnabled = !settings.Dock;   // and it is always in front of it
            foreach (KeyValuePair<BarItem, CheckBox> pair in _barBoxes) pair.Value.IsChecked = settings.Has(pair.Key);
            FillSizes(BarSizeBox, settings.Scale);
            RebuildPreview();
        }
        finally { _loading = before; }
    }

    /// <summary>Puts the current choices of the desktop widget into the controls (without raising any event).</summary>
    public void LoadWidget(BarSettings settings)
    {
        _bar = settings;
        bool before = _loading;
        _loading = true;
        try
        {
            WidgetShowSwitch.IsOn = settings.WidgetVisible;
            WidgetTopSwitch.IsOn = settings.WidgetTop;
            FillSizes(WidgetSizeBox, settings.WidgetScale);
            RebuildWidgetPreview();
        }
        finally { _loading = before; }
    }

    /// <summary>The numbers of the moment for the previews of the bar and of the widget.</summary>
    public void ShowPreviews(MonitorSnapshot snapshot, bool local, bool busy)
    {
        _lastSnapshot = snapshot;
        _previewLocal = local;
        _previewBusy = busy;
        _preview?.Update(snapshot, local, busy);
        _widgetPreview?.Update(snapshot, local, busy);
    }

    /// <summary>Small, normal and big, plus the exact percentage when the size was changed with Ctrl + wheel.</summary>
    private static void FillSizes(ComboBox box, double scale)
    {
        var wanted = new List<string>();
        for (int i = 0; i < SizePresets.Length; i++)
        {
            string name = Lang.T(i == 0 ? "menu.small" : i == 1 ? "menu.normal" : "menu.big");
            wanted.Add(name + " (" + Math.Round(SizePresets[i] * 100).ToString(Lang.Culture) + " %)");
        }
        int at = Array.FindIndex(SizePresets, p => Math.Abs(p - scale) < 0.02);
        if (at < 0)
        {
            wanted.Add(Math.Round(scale * 100).ToString(Lang.Culture) + " %");
            at = SizePresets.Length;
        }
        bool same = box.Items.Count == wanted.Count;
        for (int i = 0; same && i < wanted.Count; i++) same = Equals(box.Items[i], wanted[i]);
        if (!same)
        {
            box.Items.Clear();
            foreach (string text in wanted) box.Items.Add(text);
        }
        if (box.SelectedIndex != at) box.SelectedIndex = at;
    }

    /// <summary>The same bar as on the screen, drawn here: it follows the choice of indicators and of style at once.</summary>
    private void RebuildPreview()
    {
        if (_bar == null) return;
        string sig = string.Join(",", _bar.Items) + "|" + _bar.Compact + "|" + Lang.Code;
        if (sig == _barSig && _preview != null) return;
        _barSig = sig;
        var view = new BarView { IsHitTestVisible = false };
        view.Configure(_bar.Items, _bar.Compact);
        _preview = view;
        BarPreviewBox.Child = view;
        if (_lastSnapshot != null) view.Update(_lastSnapshot, _previewLocal, _previewBusy);
    }

    /// <summary>The same widget as on the screen, drawn here (built again when the language changes: the labels are measured when it is built).</summary>
    private void RebuildWidgetPreview()
    {
        if (_bar == null) return;
        if (_widgetPreview != null && _widgetSig == Lang.Code) return;
        _widgetSig = Lang.Code;
        var view = new WidgetView { IsHitTestVisible = false };
        _widgetPreview = view;
        WidgetPreviewBox.Child = view;
        if (_lastSnapshot != null) view.Update(_lastSnapshot, _previewLocal, _previewBusy);
    }

    private void OnBarItemToggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var chosen = new List<BarItem>();
        foreach (BarItem item in BarSettings.AllItems)
        {
            if (_barBoxes[item].IsChecked == true) chosen.Add(item);
        }
        if (chosen.Count == 0 && _bar != null)
        {
            // the bar needs at least one indicator: the box that was just cleared comes back
            LoadBar(_bar);
            return;
        }
        BarItemsChanged?.Invoke(chosen);
    }

    private static void FillPresets(ComboBox box, int[] values, string unit, int current)
    {
        box.Items.Clear();
        int best = 0;
        for (int i = 0; i < values.Length; i++)
        {
            box.Items.Add(values[i].ToString(Lang.Culture) + " " + unit);
            if (Math.Abs(values[i] - current) < Math.Abs(values[best] - current)) best = i;
        }
        box.SelectedIndex = best;
    }

    /// <summary>The disks of this computer, each with a box that is ticked when the disk is shown. Rebuilt only when something changed, so a click is never lost.</summary>
    public void ShowDrives(IReadOnlyList<DriveEntry> all, IReadOnlyCollection<string> shown)
    {
        string sig = Signature(all, shown);
        if (sig == _driveSig) return;
        _driveSig = sig;
        _drives = all;
        _loading = true;
        try
        {
            DiskChecks.Children.Clear();
            NoDisks.Visibility = all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (DriveEntry d in all)
            {
                string name = d.Label.Length > 0 ? d.Label : Lang.T(d.Removable ? "menu.removable" : "menu.disk");
                var box = new CheckBox
                {
                    Content = d.Letter + "   " + name + "   (" + Fmt.Bytes(d.TotalBytes) + ")",
                    IsChecked = shown.Contains(d.Letter),
                    Tag = d.Letter,
                };
                box.Checked += OnDiskToggled;
                box.Unchecked += OnDiskToggled;
                DiskChecks.Children.Add(box);
            }
        }
        finally { _loading = false; }
    }

    private static string Signature(IReadOnlyList<DriveEntry> all, IReadOnlyCollection<string> shown) =>
        string.Join(";", all.Select(d => d.Letter + "|" + d.Label + "|" + d.TotalBytes)) + "#" + string.Join(",", shown.OrderBy(x => x, StringComparer.Ordinal)) + "#" + Lang.Code;

    private void OnDiskToggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var letters = new List<string>();
        foreach (UIElement child in DiskChecks.Children)
        {
            if (child is CheckBox cb && cb.IsChecked == true && cb.Tag is string letter) letters.Add(letter);
        }
        _driveSig = Signature(_drives, letters);   // this is what the screen shows now: no rebuild when the same list comes back
        DisksChanged?.Invoke(letters);
    }
}
