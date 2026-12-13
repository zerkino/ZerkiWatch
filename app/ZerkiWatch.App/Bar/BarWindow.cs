using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using ZerkiWatch.Core.Bar;
using ZerkiWatch.Core.Monitoring;

namespace ZerkiWatch.Bar;

/// <summary>The floating bar: the indicators of <see cref="BarView"/> in a window of their own, near the clock.</summary>
internal sealed class BarWindow : FloatingWindow
{
    private readonly BarView _view = new();
    private MonitorSnapshot? _last;
    private bool _local;
    private bool _busy;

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
    }

    /// <summary>The numbers of the moment. Nothing is drawn while the bar is hidden.</summary>
    public void Update(MonitorSnapshot snapshot, bool local, bool busy)
    {
        _last = snapshot;
        _local = local;
        _busy = busy;
        if (IsShown) _view.Update(snapshot, local, busy);
    }

    protected override bool InToggleZone(double x) => _view.ToggleWidth > 0 && x < _view.ToggleWidth * Scale;

    protected override PxPoint DefaultPlace(int width, int height, PxRect screen, PxRect work, double dpi)
    {
        return BarGeometry.DefaultPosition(width, height, screen, work, (int)Math.Round(12 * dpi), (int)Math.Round(240 * dpi));
    }

    protected override void OnShown()
    {
        if (_last != null) _view.Update(_last, _local, _busy);
    }
}
