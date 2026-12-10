using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Monitoring;

namespace ZerkiWatch;

/// <summary>The Settings tab: language, start with Windows, alerts and the disks that are shown. Every change is reported by an event and applied at once.</summary>
public sealed partial class SettingsPage : UserControl
{
    private static readonly int[] SpeedPresets = { 10, 25, 50, 100, 250, 500, 1000 };
    private static readonly int[] CutPresets = { 5, 15, 30, 60, 120, 240 };

    private bool _loading;
    private string _langWanted = "";
    private int _speed;
    private int _cut;
    private string _driveSig = "";
    private IReadOnlyList<DriveEntry> _drives = Array.Empty<DriveEntry>();

    /// <summary>The chosen language code, "" for automatic.</summary>
    public event Action<string>? LanguageChosen;

    public event Action<bool>? AutostartChanged;

    /// <summary>Mbps, 0 = off.</summary>
    public event Action<int>? AlertSpeedChanged;

    /// <summary>Minutes, 0 = off.</summary>
    public event Action<int>? AlertCutChanged;

    /// <summary>The letters of the disks to show ("C:").</summary>
    public event Action<IReadOnlyList<string>>? DisksChanged;

    public SettingsPage()
    {
        InitializeComponent();
        LangBox.SelectionChanged += (_, _) =>
        {
            if (_loading || LangBox.SelectedIndex < 0) return;
            string code = LangBox.SelectedIndex == 0 ? "" : Lang.Db.Codes.ElementAt(LangBox.SelectedIndex - 1);
            // the language change rebuilds this very list: do it after the click is over
            DispatcherQueue.TryEnqueue(() => LanguageChosen?.Invoke(code));
        };
        AutoSwitch.Toggled += (_, _) =>
        {
            if (!_loading) AutostartChanged?.Invoke(AutoSwitch.IsOn);
        };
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
            AutoLabel.Text = Lang.T("menu.auto");
            AlertSpeedLabel.Text = Lang.T("set.alert_speed");
            AlertCutLabel.Text = Lang.T("set.alert_cut");
            NoDisks.Text = Lang.T("menu.nodisks");

            LangBox.Items.Clear();
            LangBox.Items.Add(Lang.T("menu.lang_auto"));
            foreach (string code in Lang.Db.Codes) LangBox.Items.Add(Lang.Db.NameOf(code));
            int at = _langWanted.Length == 0 ? 0 : Lang.Db.Codes.ToList().IndexOf(_langWanted) + 1;
            LangBox.SelectedIndex = Math.Max(0, at);

            FillPresets(AlertSpeedBox, SpeedPresets, "Mbps", _speed > 0 ? _speed : 50);
            FillPresets(AlertCutBox, CutPresets, Lang.T("set.min"), _cut > 0 ? _cut : 30);
            _driveSig = "";   // the disk names are written again with the new language
        }
        finally { _loading = false; }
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
