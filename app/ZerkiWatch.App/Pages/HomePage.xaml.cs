using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using ZerkiWatch.Core.Firewall;
using ZerkiWatch.Core.Formatting;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Modes;
using ZerkiWatch.Core.Monitoring;

namespace ZerkiWatch;

/// <summary>The Home tab: big switch, state of the connection, timed cut, speeds, applications and services.</summary>
public sealed partial class HomePage : UserControl
{
    public HomePage()
    {
        InitializeComponent();
        DlSpark.SetColor(Palette.Col("ZwDl"));
        UlSpark.SetColor(Palette.Col("ZwUl"));
        Power.Clicked += (_, _) => PowerClicked?.Invoke();
        RetestBtn.Click += (_, _) => RetestClicked?.Invoke();
        Cut15.Click += (_, _) => CutClicked?.Invoke(TimedCutKind.Minutes15);
        Cut30.Click += (_, _) => CutClicked?.Invoke(TimedCutKind.Minutes30);
        Cut60.Click += (_, _) => CutClicked?.Invoke(TimedCutKind.Minutes60);
        CutTomorrow.Click += (_, _) => CutClicked?.Invoke(TimedCutKind.TomorrowAt7);
        CutCancel.Click += (_, _) => CutClicked?.Invoke(TimedCutKind.Cancel);
        ApplyTexts();
    }

    public event Action? PowerClicked;

    public event Action? RetestClicked;

    public event Action<TimedCutKind>? CutClicked;

    /// <summary>Texts that do not change while the application runs (call again after a language change).</summary>
    public void ApplyTexts()
    {
        NameBox.Text = Lang.T("ui.local_net");
        RetestBtn.Content = Lang.T("ui.retest");
        CutTitle.Text = Lang.T("ui.cut_for").ToUpper(Lang.Culture);
        Cut15.Content = Lang.T("p.cut_15");
        Cut30.Content = Lang.T("p.cut_30");
        Cut60.Content = Lang.T("p.cut_60");
        CutTomorrow.Content = Lang.T("p.cut_tomorrow");
        CutCancel.Content = Lang.T("menu.cut_cancel");
        DlTitle.Text = Lang.T("ui.recv");
        UlTitle.Text = Lang.T("ui.send");
        AppsTitle.Text = Lang.T("ui.apps");
        ServicesTitle.Text = Lang.T("ui.services");
        AutomationProperties.SetName(Power, Lang.T("menu.cut"));
    }

    /// <summary>Everything that depends on the switch: its look, the lines under it, the timed cut.</summary>
    public void ShowMode(ModeController m)
    {
        bool local = m.Mode == NetMode.Local;
        Power.SetState(local, m.Switching);

        if (m.Switching)
        {
            StateTitle.Text = Lang.T("ui.wait");
            StateTitle.Foreground = Palette.Brush("ZwMuted");
            StateSub.Text = "";
        }
        else
        {
            StateTitle.Text = Lang.T(local ? "ui.local" : "ui.on");
            StateTitle.Foreground = Palette.Brush(local ? "ZwRed" : "ZwGreen");
            StateSub.Text = Lang.T(local ? "ui.local_sub" : "ui.on_sub");
        }

        if (m.ErrorKey != null || m.ErrorText != null)
        {
            string text = m.ErrorKey != null ? Lang.Tf(m.ErrorKey, m.ErrorArgs) : m.ErrorText ?? "";
            SetRow(DotNet, ValNet, Tone.Muted, "--");
            SetRow(DotBox, ValBox, Tone.Muted, "--");
            Msg.Text = Lang.Tf("ui.error", text);
            Msg.Foreground = Palette.Brush("ZwRed");
        }
        else if (m.Tests != null)
        {
            TestLines t = TestMessages.From(local, m.Tests.Internet, m.Tests.Box);
            SetRow(DotNet, ValNet, t.InternetTone, Lang.T(t.InternetKey));
            SetRow(DotBox, ValBox, t.BoxTone, Lang.T(t.BoxKey));
            Msg.Text = Lang.T(t.MessageKey);
            Msg.Foreground = Palette.ToneBrush(t.MessageTone);
        }
        else
        {
            SetRow(DotNet, ValNet, Tone.Muted, m.Busy ? Lang.T("ui.testing") : "--");
            SetRow(DotBox, ValBox, Tone.Muted, m.Busy ? Lang.T("ui.testing") : "--");
            Msg.Text = "";
        }

        RetestBtn.IsEnabled = !m.Busy;
        bool timed = m.CutUntilUtc != null && local;
        CutTitle.Visibility = timed ? Visibility.Collapsed : Visibility.Visible;
        CutButtons.Visibility = timed ? Visibility.Collapsed : Visibility.Visible;
        CutActive.Visibility = timed ? Visibility.Visible : Visibility.Collapsed;
        foreach (Button b in new[] { Cut15, Cut30, Cut60, CutTomorrow, CutCancel }) b.IsEnabled = !m.Busy;
        if (timed)
        {
            string at = m.CutUntilUtc!.Value.ToLocalTime().ToString("t", Lang.Culture);
            CutActiveText.Text = Lang.Tf("menu.cut_until", at);
        }
    }

    private static void SetRow(Microsoft.UI.Xaml.Shapes.Ellipse dot, TextBlock value, Tone tone, string text)
    {
        Brush brush = Palette.ToneBrush(tone);
        dot.Fill = brush;
        value.Text = text;
        value.Foreground = brush;
    }

    /// <summary>Speeds, curves and the two lists (called once per second).</summary>
    public void ShowMonitor(MonitorSnapshot s)
    {
        DlValue.Text = Units.FormatMbps(s.DlMbps, Lang.Culture);
        UlValue.Text = Units.FormatMbps(s.UlMbps, Lang.Culture);
        DlSpark.SetData(s.HistDl);
        UlSpark.SetData(s.HistUl);
        string empty = s.EtwStatus == "ok" ? Lang.T("ui.noact") : s.EtwStatus == "starting" ? Lang.T("ui.wait") : Lang.T("ui.noetw");
        AppsList.SetRows(s.Apps, Palette.Brush("ZwDl"), empty);
        ServicesList.SetRows(s.Services, Palette.Brush("ZwUl"), empty);
    }
}
