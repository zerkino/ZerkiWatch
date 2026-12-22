using System;
using System.Collections.Generic;
using Windows.Graphics;
using ZerkiWatch.Bar;
using ZerkiWatch.Core.Bar;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Firewall;
using ZerkiWatch.Core.Monitoring;
using ZerkiWatch.Tray;

namespace ZerkiWatch;

/// <summary>The desktop widget (the dial and its four boxes): its window, its menu and what is kept about it.</summary>
public sealed partial class MainWindow
{
    private WidgetWindow CreateWidget()
    {
        var widget = new WidgetWindow(_barSettings);
        widget.ToggleRequested += () => _ = _mode.ToggleAsync();
        widget.OpenRequested += ShowMain;
        widget.MenuRequested += (x, y) => _queue.TryEnqueue(() => ShowFloatingMenu(BuildWidgetMenu, x, y, "widget menu"));   // the menu waits for its own click: after this event is over
        widget.Moved += OnWidgetMoved;
        widget.ScaleChanged += OnWidgetScaleChanged;
        widget.ShownChanged += UpdateSlow;
        return widget;
    }

    private void UpdateWidget(MonitorSnapshot s)
    {
        _widget.Update(s, _mode.Mode == NetMode.Local, _mode.Busy);
    }

    /// <summary>The choices about the widget: the sub-menu near the clock and the end of the menu of the widget itself.</summary>
    private List<TrayMenuItem> BuildWidgetItems()
    {
        double scale = _barSettings.WidgetScale;
        var sizes = new List<TrayMenuItem>
        {
            new() { Id = (int)Cmd.WidgetSmall, Text = Lang.T("menu.small"), Checked = Math.Abs(scale - SmallScale) < 0.02 },
            new() { Id = (int)Cmd.WidgetNormal, Text = Lang.T("menu.normal"), Checked = Math.Abs(scale - NormalScale) < 0.02 },
            new() { Id = (int)Cmd.WidgetBig, Text = Lang.T("menu.big"), Checked = Math.Abs(scale - BigScale) < 0.02 },
        };
        return new List<TrayMenuItem>
        {
            new() { Id = (int)Cmd.WidgetShow, Text = Lang.T("menu.widget_show"), Checked = _barSettings.WidgetVisible },
            new() { Id = (int)Cmd.WidgetTop, Text = Lang.T("menu.widget_top"), Checked = _barSettings.WidgetTop },
            new() { Text = Lang.T("menu.widget_size"), Children = sizes },
            new() { Id = (int)Cmd.WidgetReset, Text = Lang.T("menu.widget_reset") },
        };
    }

    /// <summary>The menu of a right click on the widget itself.</summary>
    private List<TrayMenuItem> BuildWidgetMenu()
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
        menu.AddRange(BuildWidgetItems());
        menu.Add(new TrayMenuItem { Text = Lang.T("menu.bar"), Children = BuildBarItems() });
        menu.Add(TrayMenuItem.Line());
        menu.Add(new TrayMenuItem { Id = (int)Cmd.History, Text = Lang.T("menu.history") });
        menu.Add(new TrayMenuItem { Id = (int)Cmd.Remote, Text = Lang.T("menu.iphone") });
        menu.Add(new TrayMenuItem { Id = (int)Cmd.Settings, Text = Lang.T("menu.settings") });
        menu.Add(new TrayMenuItem { Id = (int)Cmd.Quit, Text = Lang.T("menu.quit") });
        return menu;
    }

    private void SaveWidget()
    {
        _barSettings.Save(_config);
        SaveConfig();
        SettingsView.LoadWidget(_barSettings);
    }

    private void SetWidgetShown(bool shown)
    {
        _barSettings.WidgetVisible = shown;
        _widget.SetWanted(shown);
        SaveWidget();
    }

    private void SetWidgetTop(bool top)
    {
        _barSettings.WidgetTop = top;
        _widget.Top = top;
        SaveWidget();
    }

    private void SetWidgetScale(double scale)
    {
        _barSettings.WidgetScale = BarSettings.ClampScale(scale);
        _widget.Scale = _barSettings.WidgetScale;
        RememberWidgetPlace();
        SaveWidget();
    }

    private void ResetWidget()
    {
        _barSettings.WidgetX = null;
        _barSettings.WidgetY = null;
        _widget.PlaceDefault();
        SaveWidget();
    }

    /// <summary>The widget was dragged: its place is kept for the next start.</summary>
    private void OnWidgetMoved()
    {
        RememberWidgetPlace(true);
        SaveWidget();
    }

    /// <summary>Ctrl + wheel on the widget.</summary>
    private void OnWidgetScaleChanged()
    {
        _barSettings.WidgetScale = _widget.Scale;
        RememberWidgetPlace();
        SaveWidget();
    }

    /// <summary>The place is saved once the widget has been moved (or when a size change moved it); until then it is the default one, worked out again at each start.</summary>
    private void RememberWidgetPlace(bool force = false)
    {
        if (!force && _barSettings.WidgetX == null) return;
        PointInt32 at = _widget.Position;
        _barSettings.WidgetX = at.X;
        _barSettings.WidgetY = at.Y;
    }
}
