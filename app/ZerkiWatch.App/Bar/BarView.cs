using System;
using System.Collections.Generic;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Color = Windows.UI.Color;   // not "using Windows.UI;": it would clash with Microsoft.UI.Colors
using ZerkiWatch.Controls;
using ZerkiWatch.Core.Bar;
using ZerkiWatch.Core.Diagnostics;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Monitoring;

namespace ZerkiWatch.Bar;

/// <summary>Fonts and small helpers of the bar.</summary>
internal static class Ui
{
    public static readonly FontFamily Sans = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily Mono = new("Cascadia Mono, Consolas");
    public static readonly SolidColorBrush Clear = new(Colors.Transparent);

    /// <summary>True while a mouse button is held on a floating window (a click, or the start of a drag): no tooltip opens then.</summary>
    public static bool Held { get; set; }

    /// <summary>A tooltip that closes again at once when it would open during a press: it popped up in the middle of a drag and took the pointer.</summary>
    public static ToolTip NewTip()
    {
        var tip = new ToolTip();
        tip.Opened += (_, _) =>
        {
            if (Held) tip.IsOpen = false;
        };
        return tip;
    }

    public static TextBlock Text(double size, string brush, FontFamily family, Windows.UI.Text.FontWeight weight, int spacing = 0)
    {
        return new TextBlock
        {
            FontSize = size,
            FontFamily = family,
            FontWeight = weight,
            CharacterSpacing = spacing,
            Foreground = Palette.Brush(brush),
            IsTextScaleFactorEnabled = false,
            TextWrapping = TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    /// <summary>Width of a text as it will be drawn, so that each number gets a fixed place whatever font Windows really found.</summary>
    public static double WidthOf(TextBlock like, string text)
    {
        var probe = new TextBlock
        {
            Text = text,
            FontSize = like.FontSize,
            FontFamily = like.FontFamily,
            FontWeight = like.FontWeight,
            CharacterSpacing = like.CharacterSpacing,
            IsTextScaleFactorEnabled = false,
        };
        probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Math.Ceiling(probe.DesiredSize.Width);
    }

    public static string Whole(double percent) => Math.Round(percent).ToString("0", Lang.Culture);

    /// <summary>An arrow in an 18 x 18 square: down for what is received, up for what is sent.</summary>
    public static Path Arrow(bool down, Brush stroke)
    {
        var geometry = new PathGeometry();
        var shaft = new PathFigure { StartPoint = new Point(9, 4.5), IsClosed = false };
        shaft.Segments.Add(new LineSegment { Point = new Point(9, 13.5) });
        geometry.Figures.Add(shaft);
        double tip = down ? 13.5 : 4.5;
        double back = down ? 9.9 : 8.1;
        var head = new PathFigure { StartPoint = new Point(5.4, back), IsClosed = false };
        head.Segments.Add(new LineSegment { Point = new Point(9, tip) });
        head.Segments.Add(new LineSegment { Point = new Point(12.6, back) });
        geometry.Figures.Add(head);
        return new Path
        {
            Data = geometry,
            Stroke = stroke,
            StrokeThickness = 1.7,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 18,
            Height = 18,
        };
    }
}

/// <summary>What the indicators say (numbers and tooltips): the bar and the widget show the same things.</summary>
internal static class Readings
{
    public static string ModeTip(MonitorSnapshot s, bool local)
    {
        return Lang.T(local ? "menu.restore" : "menu.cut")
            + "\n" + Lang.Tf("tip.net", s.AdapterName.Length > 0 ? s.AdapterName : Lang.T("tip.net_none"))
            + "\n" + Lang.Tf("tip.link", Fmt.Link(s.LinkMbps));
    }

    public static string RateTip(MonitorSnapshot s)
    {
        return Lang.Tf("tip.rate", Mbps(s.DlMbps), Mbps(s.UlMbps))
            + "\n" + Lang.Tf("tip.total", Fmt.Bytes(s.TotalRxBytes), Fmt.Bytes(s.TotalTxBytes));
    }

    private static string Mbps(double mbps) => ZerkiWatch.Core.Formatting.Units.FormatMbps(mbps, Lang.Culture);

    /// <summary>Label, load in percent (-1 = not known) and tooltip of the processor, the memory, the graphics card or the first disk.</summary>
    public static (string Label, double Percent, string Tip) Gauge(GaugeKind kind, MonitorSnapshot s)
    {
        double percent = -1;
        string label;
        string tip;
        switch (kind)
        {
            case GaugeKind.Cpu:
                label = "CPU";
                percent = s.CpuPercent;
                tip = Lang.Tf("tip.cpu", Ui.Whole(percent));
                break;
            case GaugeKind.Ram:
                label = "RAM";
                percent = s.RamPercent;
                tip = Lang.Tf("tip.ram", Fmt.Bytes(s.RamUsedBytes), Fmt.Bytes(s.RamTotalBytes), Ui.Whole(percent));
                break;
            case GaugeKind.Gpu:
                label = "GPU";
                HardwareSample hw = s.Hardware;
                if (hw.GpuAvailable)
                {
                    percent = hw.GpuPercent;
                    tip = Lang.Tf("tip.gpu", Ui.Whole(percent));
                    if (hw.GpuName.Length > 0) tip += "\n" + hw.GpuName;
                    if (hw.VramTotalBytes > 0) tip += "\n" + Lang.Tf("tip.vram", Fmt.Bytes(hw.VramUsedBytes), Fmt.Bytes(hw.VramTotalBytes));
                }
                else
                {
                    tip = Lang.T("tip.gpu_none");
                }
                break;
            default:
                label = "DSK";
                if (s.Hardware.Disks.Count > 0)
                {
                    DiskInfo d = s.Hardware.Disks[0];
                    label = d.Letter;
                    percent = d.UsedPercent;
                    tip = Lang.Tf("tip.disk", d.Letter, Fmt.Bytes(d.UsedBytes), Fmt.Bytes(d.TotalBytes), Ui.Whole(percent), d.HasActivity ? Ui.Whole(d.ActivityPercent) : "--");
                }
                else
                {
                    tip = Lang.T("tip.disk_none");
                }
                break;
        }
        return (label, percent, tip);
    }
}

/// <summary>
/// One indicator of the bar: a number on the first line and, in the full style, a curve or a meter on the second.
/// It lights up under the mouse and explains itself in a tooltip.
/// </summary>
internal abstract class BarSegment : Grid
{
    protected const double PadX = 10;
    private const double FirstRow = 20;
    private const double SecondRow = 10;

    protected BarSegment(bool slim)
    {
        Background = Ui.Clear;
        CornerRadius = new CornerRadius(6);
        VerticalAlignment = VerticalAlignment.Center;
        Padding = new Thickness(0, 4, 0, 4);
        RowSpacing = 3;
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(FirstRow) });
        if (!slim) RowDefinitions.Add(new RowDefinition { Height = new GridLength(SecondRow) });
        PointerEntered += (_, _) => Background = Palette.Brush("ZwHover");
        PointerExited += (_, _) => Background = Ui.Clear;
        PointerPressed += (_, _) =>
        {
            if (ToolTipService.GetToolTip(this) is ToolTip tip) tip.IsOpen = false;   // a click (or the menu that follows a right click) is not a moment for a tooltip
        };
    }

    public abstract void Apply(MonitorSnapshot s, bool local, bool busy);

    protected static void SetTip(ToolTip tip, string text)
    {
        if (!Equals(tip.Content, text)) tip.Content = text;
    }
}

/// <summary>INTERNET (green) or LOCAL (red) with a dot; a click on it cuts or restores Internet.</summary>
internal sealed class ModeSegment : BarSegment
{
    private readonly SolidColorBrush _dot = new(Colors.Gray);
    private readonly SolidColorBrush _halo = new(Colors.Gray);
    private readonly SolidColorBrush _ink = new(Colors.Gray);
    private readonly StackPanel _row;
    private readonly TextBlock _label;
    private readonly ToolTip _tip = Ui.NewTip();
    private Storyboard? _pulse;
    private bool? _local;
    private bool _busy;

    public ModeSegment(bool slim) : base(slim)
    {
        _label = Ui.Text(11, "ZwText", Ui.Sans, Microsoft.UI.Text.FontWeights.Bold, 110);
        _label.Foreground = _ink;
        _label.Width = Math.Max(Ui.WidthOf(_label, Lang.T("bar.internet")), Ui.WidthOf(_label, Lang.T("bar.local"))) + 2;

        var dotHost = new Grid { Width = 15, Height = 15, VerticalAlignment = VerticalAlignment.Center };
        dotHost.Children.Add(new Ellipse { Width = 15, Height = 15, Fill = _halo });
        dotHost.Children.Add(new Ellipse { Width = 9, Height = 9, Fill = _dot });

        _row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(PadX, 0, PadX, 0),
        };
        _row.Children.Add(dotHost);
        _row.Children.Add(_label);
        Children.Add(_row);
        Width = 15 + 8 + _label.Width + 2 * PadX;

        if (!slim)
        {
            var line = new Rectangle
            {
                Height = 3,
                RadiusX = 1.5,
                RadiusY = 1.5,
                Fill = _dot,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(PadX, 0, PadX, 0),
            };
            SetRow(line, 1);
            Children.Add(line);
        }
        ToolTipService.SetToolTip(this, _tip);
        ProtectedCursor = Microsoft.UI.Input.InputSystemCursor.Create(Microsoft.UI.Input.InputSystemCursorShape.Hand);
    }

    public override void Apply(MonitorSnapshot s, bool local, bool busy)
    {
        if (_local != local)
        {
            bool first = _local == null;
            _local = local;
            Color color = Palette.Col(local ? "ZwRed" : "ZwGreen");
            double ms = first ? 0 : 350;
            Fx.Tint(_dot, color, ms);
            Fx.Tint(_halo, Palette.Alpha(color, 0x42), ms);
            Fx.Tint(_ink, color, ms);
            _label.Text = Lang.T(local ? "bar.local" : "bar.internet");
        }
        if (_busy != busy)
        {
            _busy = busy;
            Pulse(busy);
        }
        SetTip(_tip, Readings.ModeTip(s, local));
    }

    /// <summary>While the firewall is being changed the mode blinks softly.</summary>
    private void Pulse(bool on)
    {
        try
        {
            if (on && _pulse == null)
            {
                var animation = new DoubleAnimation
                {
                    From = 1,
                    To = 0.35,
                    Duration = new Duration(TimeSpan.FromMilliseconds(520)),
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                };
                Storyboard.SetTarget(animation, _row);
                Storyboard.SetTargetProperty(animation, "Opacity");
                _pulse = new Storyboard();
                _pulse.Children.Add(animation);
                _pulse.Begin();
            }
            else if (!on && _pulse != null)
            {
                _pulse.Stop();
                _pulse = null;
                _row.Opacity = 1;
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("bar pulse", ex);
        }
    }
}

/// <summary>Speed received or sent: arrow, number, unit that follows the size, and the last seconds as a small curve.</summary>
internal sealed class RateSegment : BarSegment
{
    private readonly bool _down;
    private readonly TextBlock _value;
    private readonly TextBlock _unit;
    private readonly Sparkline? _curve;
    private readonly ToolTip _tip = Ui.NewTip();
    private string _valueText = "";
    private string _unitText = "";

    public RateSegment(bool down, bool slim) : base(slim)
    {
        _down = down;
        string accent = down ? "ZwDl" : "ZwUl";
        _value = Ui.Text(15, "ZwText", Ui.Mono, Microsoft.UI.Text.FontWeights.SemiBold);
        _value.Width = Ui.WidthOf(_value, "88.8") + 2;
        _value.TextAlignment = TextAlignment.Right;
        _unit = Ui.Text(9.5, "ZwMuted", Ui.Sans, Microsoft.UI.Text.FontWeights.SemiBold, 40);
        _unit.Width = Math.Max(Ui.WidthOf(_unit, "Mbps"), Math.Max(Ui.WidthOf(_unit, "kbps"), Ui.WidthOf(_unit, "Gbps"))) + 1;

        Color color = Palette.Col(accent);
        var badge = new Grid { Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Center };
        badge.Children.Add(new Ellipse { Fill = new SolidColorBrush(Palette.Alpha(color, 0x2E)) });
        badge.Children.Add(Ui.Arrow(down, Palette.Brush(accent)));

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(PadX, 0, PadX, 0),
        };
        row.Children.Add(badge);
        row.Children.Add(_value);
        row.Children.Add(_unit);
        Children.Add(row);
        Width = 18 + 5 + _value.Width + 5 + _unit.Width + 2 * PadX;

        if (!slim)
        {
            _curve = new Sparkline { Height = 10, Capacity = 40, Thickness = 1.5, Margin = new Thickness(PadX, 0, PadX, 0) };
            _curve.SetColor(color);
            SetRow(_curve, 1);
            Children.Add(_curve);
        }
        ToolTipService.SetToolTip(this, _tip);
    }

    public override void Apply(MonitorSnapshot s, bool local, bool busy)
    {
        (string value, string unit) = BarFormat.Rate(_down ? s.DlMbps : s.UlMbps, Lang.Culture);
        if (value != _valueText)
        {
            _valueText = value;
            _value.Text = value;
        }
        if (unit != _unitText)
        {
            _unitText = unit;
            _unit.Text = unit;
        }
        _curve?.SetData(_down ? s.HistDl : s.HistUl, 1);
        SetTip(_tip, Readings.RateTip(s));
    }
}

internal enum GaugeKind
{
    Cpu,
    Ram,
    Gpu,
    Disk,
}

/// <summary>Processor, memory, graphics card or first disk: a label, a whole percent and a thin meter that turns amber and red when it gets full.</summary>
internal sealed class GaugeSegment : BarSegment
{
    private readonly GaugeKind _kind;
    private readonly TextBlock _label;
    private readonly TextBlock _value;
    private readonly TextBlock _unit;
    private readonly Border? _fill;
    private readonly ScaleTransform? _grow;
    private readonly ToolTip _tip = Ui.NewTip();
    private string _labelText = "";
    private string _valueText = "";
    private double _shown;
    private bool _first = true;

    public GaugeSegment(GaugeKind kind, bool slim) : base(slim)
    {
        _kind = kind;
        _label = Ui.Text(10, "ZwMuted", Ui.Sans, Microsoft.UI.Text.FontWeights.SemiBold, 70);
        double labelWidth = 0;
        foreach (string sample in new[] { "CPU", "RAM", "GPU", "DSK", "W:" }) labelWidth = Math.Max(labelWidth, Ui.WidthOf(_label, sample));
        _label.Width = labelWidth + 1;
        _value = Ui.Text(15, "ZwText", Ui.Mono, Microsoft.UI.Text.FontWeights.SemiBold);
        _value.Width = Ui.WidthOf(_value, "888") + 1;
        _value.TextAlignment = TextAlignment.Right;
        _unit = Ui.Text(10, "ZwMuted", Ui.Sans, Microsoft.UI.Text.FontWeights.SemiBold);
        _unit.Text = "%";
        _unit.Width = Ui.WidthOf(_unit, "%") + 1;

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(PadX, 0, PadX, 0),
        };
        row.Children.Add(_label);
        row.Children.Add(_value);
        row.Children.Add(_unit);
        Children.Add(row);
        Width = _label.Width + 4 + _value.Width + 4 + _unit.Width + 2 * PadX;

        if (!slim)
        {
            _grow = new ScaleTransform { ScaleX = 0 };
            _fill = new Border
            {
                CornerRadius = new CornerRadius(2),
                Background = Palette.Brush("ZwGreen"),
                RenderTransformOrigin = new Point(0, 0.5),
                RenderTransform = _grow,
            };
            var meter = new Grid { Height = 4, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(PadX, 0, PadX, 0) };
            meter.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = Palette.Brush("ZwTrack") });
            meter.Children.Add(_fill);
            SetRow(meter, 1);
            Children.Add(meter);
        }
        ToolTipService.SetToolTip(this, _tip);
    }

    public override void Apply(MonitorSnapshot s, bool local, bool busy)
    {
        (string label, double percent, string tip) = Readings.Gauge(_kind, s);

        if (label != _labelText)
        {
            _labelText = label;
            _label.Text = label;
        }
        string value = BarFormat.Percent(percent, Lang.Culture);
        if (value != _valueText)
        {
            _valueText = value;
            _value.Text = value;
            _unit.Opacity = percent < 0 ? 0 : 1;
        }
        _value.Foreground = percent < 0 ? Palette.Brush("ZwMuted") : Palette.Brush(percent >= 85 ? "ZwRed" : "ZwText");

        ScaleTransform? grow = _grow;
        if (grow != null && _fill != null)
        {
            double fraction = BarFormat.Fraction(percent);
            _fill.Background = percent < 0 ? Palette.Brush("ZwMuted") : Palette.LoadBrush(percent);
            Fx.Move(grow, "ScaleX", _shown, fraction, _first ? 0 : 500, v => grow.ScaleX = v);
            _shown = fraction;
            _first = false;
        }
        SetTip(_tip, tip);
    }
}

/// <summary>
/// The floating bar itself: the indicators the user chose, side by side, in the full style (numbers with curves and meters)
/// or the slim style (one line).
/// </summary>
internal sealed class BarView : Grid
{
    public const double FullHeight = 46;
    public const double SlimHeight = 34;

    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly List<BarSegment> _segments = new();
    private ModeSegment? _mode;

    public BarView()
    {
        CornerRadius = new CornerRadius(8);
        BorderThickness = new Thickness(1);
        BorderBrush = Palette.Brush("ZwBarBorder");
        Padding = new Thickness(4, 0, 4, 0);
        var gradient = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        gradient.GradientStops.Add(new GradientStop { Color = Palette.Col("ZwBarTop"), Offset = 0 });
        gradient.GradientStops.Add(new GradientStop { Color = Palette.Col("ZwBarBottom"), Offset = 1 });
        Background = gradient;
        Children.Add(_row);
    }

    /// <summary>From the left edge of the bar to the end of the mode indicator (a click there cuts or restores Internet), in layout units. 0 when the mode is not shown.</summary>
    public double ToggleWidth { get; private set; }

    /// <summary>(Re)builds the indicators: also used when the language changes, since the labels are measured here.</summary>
    public void Configure(IReadOnlyList<BarItem> items, bool slim)
    {
        Height = slim ? SlimHeight : FullHeight;
        _row.Children.Clear();
        _segments.Clear();
        _mode = null;
        ToggleWidth = 0;
        bool first = true;
        foreach (BarItem item in items)
        {
            if (!first) _row.Children.Add(Separator(slim));
            first = false;
            BarSegment segment = Create(item, slim);
            if (segment is ModeSegment mode) _mode = mode;
            _segments.Add(segment);
            _row.Children.Add(segment);
        }
        if (_mode != null) ToggleWidth = BorderThickness.Left + Padding.Left + _mode.Width;
    }

    public void Update(MonitorSnapshot s, bool local, bool busy)
    {
        foreach (BarSegment segment in _segments) segment.Apply(s, local, busy);
    }

    private static BarSegment Create(BarItem item, bool slim)
    {
        switch (item)
        {
            case BarItem.Mode: return new ModeSegment(slim);
            case BarItem.Dl: return new RateSegment(true, slim);
            case BarItem.Ul: return new RateSegment(false, slim);
            case BarItem.Cpu: return new GaugeSegment(GaugeKind.Cpu, slim);
            case BarItem.Ram: return new GaugeSegment(GaugeKind.Ram, slim);
            case BarItem.Gpu: return new GaugeSegment(GaugeKind.Gpu, slim);
            default: return new GaugeSegment(GaugeKind.Disk, slim);
        }
    }

    private static Rectangle Separator(bool slim)
    {
        return new Rectangle
        {
            Width = 1,
            Height = slim ? 16 : 24,
            Fill = Palette.Brush("ZwBarLine"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 2, 0),
        };
    }
}
