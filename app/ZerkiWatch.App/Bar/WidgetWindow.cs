using System;
using Microsoft.UI.Xaml;
using ZerkiWatch.Core.Bar;
using ZerkiWatch.Core.Monitoring;

namespace ZerkiWatch.Bar;

/// <summary>The desktop widget: the dial and the four boxes of <see cref="WidgetView"/> in a window of their own, with its own size and its own "stays on top".</summary>
internal sealed class WidgetWindow : FloatingWindow
{
    private readonly WidgetView _view = new();
    private MonitorSnapshot? _last;
    private bool _local;
    private bool _busy;

    public WidgetWindow(BarSettings settings) : base("ZerkiWatch - widget", settings.WidgetTop)
    {
        SetContent(_view, Palette.Brush("ZwBarBottom"));
        OnScaled(1.0);
        Scale = settings.WidgetScale;
    }

    protected override void OnScaled(double scale)
    {
        // the corners stay the same on the screen whatever the size of the widget, like the ones that Windows cuts
        _view.CornerRadius = new CornerRadius(CornerDip / scale);
    }

    /// <summary>The labels are measured when the boxes are built: they are built again after a change of language.</summary>
    public void ApplyTexts()
    {
        _view.Configure();
        Remeasure();
        if (_last != null && IsShown) _view.Update(_last, _local, _busy);
    }

    /// <summary>The numbers of the moment. Nothing is drawn while the widget is hidden.</summary>
    public void Update(MonitorSnapshot snapshot, bool local, bool busy)
    {
        _last = snapshot;
        _local = local;
        _busy = busy;
        if (IsShown) _view.Update(snapshot, local, busy);
    }

    /// <summary>The dial works as a button: a click on it cuts or restores Internet.</summary>
    protected override bool InToggleZone(double x, double y) => _view.InDial(x / Scale, y / Scale);

    protected override PxPoint DefaultPlace(int width, int height, PxRect screen, PxRect work, double dpi)
    {
        return BarGeometry.DefaultWidgetPosition(width, work, (int)Math.Round(24 * dpi), (int)Math.Round(60 * dpi));
    }

    protected override void OnShown()
    {
        if (_last != null) _view.Update(_last, _local, _busy);
    }
}
