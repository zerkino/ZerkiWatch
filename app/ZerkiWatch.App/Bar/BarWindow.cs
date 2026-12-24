using System;
using System.Collections.Generic;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using ZerkiWatch.Core.Bar;
using ZerkiWatch.Core.Diagnostics;
using ZerkiWatch.Core.Monitoring;

namespace ZerkiWatch.Bar;

/// <summary>The floating bar: the indicators of <see cref="BarView"/> in a window of their own, near the clock.</summary>
internal sealed class BarWindow : FloatingWindow
{
    private readonly BarView _view = new();
    private MonitorSnapshot? _last;
    private bool _local;
    private bool _busy;
    private bool _dock;
    private bool _dockLogged;

    public BarWindow(BarSettings settings) : base("ZerkiWatch - bar", settings.Top)
    {
        _view.Configure(settings.Items, settings.Compact);
        SetContent(_view, Palette.Brush("ZwBarBottom"));
        OnScaled(1.0);
        Scale = settings.Scale;
    }

    protected override void OnScaled(double scale)
    {
        // the corners stay the same on the screen whatever the size of the bar, like the ones that Windows cuts
        _view.CornerRadius = new CornerRadius(CornerDip / scale);
    }

    /// <summary>Another choice of indicators or another style (also after a change of language, since the labels are measured when the bar is built).</summary>
    public void ApplyLayout(IReadOnlyList<BarItem> items, bool compact)
    {
        _view.Configure(items, compact);
        Remeasure();
        if (_last != null && IsShown) _view.Update(_last, _local, _busy);
        UpdateDock();   // the bar has another width (and height): the taskbar gives its place again
    }

    /// <summary>
    /// Built into the taskbar: next to the clock, as high as the taskbar, and it follows the taskbar (size and place are not the user's to change, and it goes
    /// away with a taskbar that hides itself). When it is switched off the owner puts the size and the place of the free bar back.
    /// </summary>
    public bool Dock
    {
        get => _dock;
        set
        {
            if (_dock == value) return;
            _dock = value;
            ForceTop = value;   // the taskbar is above the other windows: the bar must be too
            _dockLogged = false;
            if (value)
            {
                UpdateDock();
            }
            else
            {
                SetDockHidden(false);
                AppLog.Info("bar: no longer built into the taskbar");
            }
            RaiseNow();
        }
    }

    protected override bool CanMove => !_dock;

    protected override bool CanResize => !_dock;

    /// <summary>Once a second, besides what every floating window does: the taskbar may have moved, changed its height or hidden itself.</summary>
    public override void Keep()
    {
        base.Keep();
        UpdateDock();
    }

    /// <summary>Gives the bar the size and the place that the taskbar asks for (nothing when the bar is not built into it).</summary>
    public void UpdateDock()
    {
        if (!_dock) return;
        try
        {
            var taskbar = Native.Taskbar();
            if (taskbar == null) return;   // Windows does not tell where it is: the bar stays as it is
            double zoom = ScreenZoom;
            RectInt32 outer = DisplayArea.Primary.OuterBounds;
            var screen = new PxRect(outer.X, outer.Y, outer.Width, outer.Height);
            DockPlan? found = BarGeometry.Dock(taskbar.Value.Bar, screen, taskbar.Value.NotifyLeft, ContentWidth * zoom, ContentHeight * zoom, (int)Math.Round(4 * zoom), (int)Math.Round(260 * zoom));
            if (found == null) return;   // a taskbar on the side of the screen has no room for a bar of this shape: it stays where it is
            DockPlan plan = found.Value;
            SetDockHidden(!plan.Visible);
            if (!plan.Visible) return;
            if (Math.Abs(plan.Scale - Scale) > 0.005) Scale = plan.Scale;
            PointInt32 at = Position;
            if (at.X != plan.Position.X || at.Y != plan.Position.Y) AppWindow.Move(new PointInt32(plan.Position.X, plan.Position.Y));
            if (!_dockLogged)
            {
                _dockLogged = true;
                AppLog.Info("bar: built into the taskbar at " + plan.Position.X + "," + plan.Position.Y + " size " + AppWindow.Size.Width + "x" + AppWindow.Size.Height + " (taskbar " + taskbar.Value.Bar.X + "," + taskbar.Value.Bar.Y + " " + taskbar.Value.Bar.Width + "x" + taskbar.Value.Bar.Height + ", clock area from x=" + (taskbar.Value.NotifyLeft?.ToString() ?? "?") + ")");
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("bar dock", ex);
        }
    }

    /// <summary>The numbers of the moment. Nothing is drawn while the bar is hidden.</summary>
    public void Update(MonitorSnapshot snapshot, bool local, bool busy)
    {
        _last = snapshot;
        _local = local;
        _busy = busy;
        if (IsShown) _view.Update(snapshot, local, busy);
    }

    protected override bool InToggleZone(double x, double y) => _view.ToggleWidth > 0 && x < _view.ToggleWidth * Scale;

    protected override PxPoint DefaultPlace(int width, int height, PxRect screen, PxRect work, double dpi)
    {
        // as close to the clock and the icons as they allow (Windows tells where that area starts); else a fixed gap
        int clockGap = (int)Math.Round(240 * dpi);
        int? tray = Native.TrayLeft();
        if (tray is int left && left >= work.X + work.Width / 2 && left <= work.Right)
        {
            clockGap = work.Right - left + (int)Math.Round(8 * dpi);
            AppLog.Info("taskbar: the notification area starts at x=" + left);
        }
        return BarGeometry.DefaultPosition(width, height, screen, work, (int)Math.Round(12 * dpi), clockGap);
    }

    protected override void OnShown()
    {
        if (_last != null) _view.Update(_last, _local, _busy);
    }
}
