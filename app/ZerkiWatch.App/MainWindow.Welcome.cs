using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using ZerkiWatch.Core.Diagnostics;
using ZerkiWatch.Core.Localization;

namespace ZerkiWatch;

/// <summary>
/// The welcome window of a first start (no config.txt yet, like the first-run assistant of the PowerShell version): language, start with Windows, floating bar and desktop widget,
/// all in one place, then Finish or Skip. It never comes back by itself, and can be opened again from the menu near the clock.
/// Not for a start hidden near the clock (nobody is looking), nor for the demo, unless --welcome asks for it.
/// </summary>
public sealed partial class MainWindow
{
    private bool _welcomeOpen;
    private DispatcherQueueTimer? _welcomeTimer;   // in a field: a timer that nobody holds could be collected before it rings

    /// <summary>At the start: opens the window a moment later, once the main window is up.</summary>
    private void StartWelcome()
    {
        bool firstStart = !_config.Has("Wizard") && _config.Count == 0;
        bool wanted = _options.Welcome ?? (firstStart && !_options.Demo && !_options.Tray);
        if (!wanted) return;
        DispatcherQueueTimer timer = _queue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(900);
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            if (_closed) return;
            try { _ = ShowWelcomeAsync(); }
            catch (Exception ex) { AppLog.Error("welcome", ex); }
        };
        _welcomeTimer = timer;
        timer.Start();
    }

    private async Task ShowWelcomeAsync()
    {
        if (_welcomeOpen || _closed) return;
        _welcomeOpen = true;
        try
        {
            ShowMain();   // the window must be on the screen to hold the dialog
            XamlRoot? root = Root.XamlRoot;
            if (root == null)
            {
                AppLog.Info("welcome: the window is not ready");
                return;
            }

            string wantedLang = _config.Get("Lang");
            List<string> codes = Lang.Db.Codes.ToList();
            var languages = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
            languages.Items.Add(Lang.T("menu.lang_auto"));
            foreach (string code in codes) languages.Items.Add(Lang.Db.NameOf(code));
            languages.SelectedIndex = wantedLang.Length == 0 ? 0 : Math.Max(0, codes.IndexOf(wantedLang) + 1);

            ToggleSwitch auto = WelcomeSwitch(AutostartOn());
            ToggleSwitch bar = WelcomeSwitch(_barSettings.BarVisible);
            ToggleSwitch widget = WelcomeSwitch(_barSettings.WidgetVisible);

            var body = new StackPanel { Spacing = 16, MinWidth = 400 };
            body.Children.Add(new TextBlock { Text = Lang.T("wiz.intro"), TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Palette.Brush("ZwMuted") });
            var language = new StackPanel { Spacing = 6 };
            language.Children.Add(new TextBlock { Text = Lang.T("wiz.lang"), FontSize = 12, Foreground = Palette.Brush("ZwMuted") });
            language.Children.Add(languages);
            body.Children.Add(language);
            body.Children.Add(WelcomeRow(Lang.T("menu.auto"), auto));
            body.Children.Add(WelcomeRow(Lang.T("menu.bar_show"), bar));
            body.Children.Add(WelcomeRow(Lang.T("menu.widget_show"), widget));

            var dialog = new ContentDialog
            {
                XamlRoot = root,
                Title = Lang.T("wiz.title"),
                Content = body,
                PrimaryButtonText = Lang.T("wiz.finish"),
                CloseButtonText = Lang.T("wiz.skip"),
                DefaultButton = ContentDialogButton.Primary,
                RequestedTheme = Palette.IsLight ? ElementTheme.Light : ElementTheme.Dark,
            };
            AppLog.Info("welcome: shown");
            ContentDialogResult result = await dialog.ShowAsync();
            if (_closed) return;

            SaveSetting("Wizard", "1");   // finished or skipped: it does not come back by itself
            if (result != ContentDialogResult.Primary)
            {
                AppLog.Info("welcome: skipped");
                return;
            }
            string chosen = languages.SelectedIndex <= 0 || languages.SelectedIndex > codes.Count ? "" : codes[languages.SelectedIndex - 1];
            if (chosen != wantedLang) SetLanguage(chosen);
            if (auto.IsOn != AutostartOn()) _ = SetAutostartAsync(auto.IsOn);
            if (bar.IsOn != _barSettings.BarVisible) SetBarShown(bar.IsOn);
            if (widget.IsOn != _barSettings.WidgetVisible) SetWidgetShown(widget.IsOn);
            AppLog.Info("welcome: finished (language " + (chosen.Length > 0 ? chosen : "automatic") + ", start with Windows " + (auto.IsOn ? "on" : "off")
                + ", bar " + (bar.IsOn ? "on" : "off") + ", widget " + (widget.IsOn ? "on" : "off") + ")");
        }
        catch (Exception ex)
        {
            AppLog.Error("welcome", ex);
        }
        finally
        {
            _welcomeOpen = false;
        }
    }

    private static ToggleSwitch WelcomeSwitch(bool on) =>
        new() { IsOn = on, OnContent = "", OffContent = "", MinWidth = 0, Margin = new Thickness(0, 0, -8, 0) };

    /// <summary>A line of text with its switch on the right (the same look as the Settings tab).</summary>
    private static Grid WelcomeRow(string text, ToggleSwitch toggle)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var label = new TextBlock { Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.Brush("ZwText") };
        AutomationProperties.SetName(toggle, text);   // what a screen reader says, and what the automatic test looks for
        Grid.SetColumn(toggle, 1);
        grid.Children.Add(label);
        grid.Children.Add(toggle);
        return grid;
    }
}
