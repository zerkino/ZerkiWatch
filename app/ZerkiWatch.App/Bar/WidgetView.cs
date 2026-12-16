using System;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using ZerkiWatch.Controls;
using ZerkiWatch.Core.Bar;
using ZerkiWatch.Core.Diagnostics;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Monitoring;

namespace ZerkiWatch.Bar;

/// <summary>
/// The dial of the widget: a ring that fills with the download speed (green; all red while Internet is cut),
/// and in the middle the number, its unit and INTERNET or LOCAL. A click on it cuts or restores Internet.
/// </summary>
internal sealed class DialView : Grid
{
    public const double Diameter = 132;
    private const double Thickness = 9;
    private const double AnimationMs = 650;

    private readonly Path _arc = new();
    private readonly PathFigure _figure = new();
    private readonly ArcSegment _segment = new();
    private readonly SolidColorBrush _ink = new(Colors.Gray);
    private readonly StackPanel _center;
    private readonly TextBlock _value;
    private readonly Run _whole = new();
    private readonly Run _separator = new() { FontSize = 14 };
    private readonly Run _fraction = new();
    private readonly TextBlock _unit;
    private readonly TextBlock _mode;
    private readonly ToolTip _tip = Ui.NewTip();
    private double _shown;
    private double _from;
    private double _to;
    private long _started;
    private bool _animating;
    private bool? _local;
    private bool _busy;
    private Storyboard? _pulse;
    private string _valueText = "";
    private string _unitText = "";

    public DialView()
    {
        Width = Diameter;
        Height = Diameter;
        Background = Ui.Clear;   // a transparent brush is what makes the empty middle of the ring answer to the mouse

        // the track and the arc are drawn the same way (same center, same radius, same corner of the dial): they cannot drift apart
        double radius = (Diameter - Thickness) / 2;
        var track = new Path
        {
            Stroke = Palette.Brush("ZwTrack"),
            StrokeThickness = Thickness,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Data = new EllipseGeometry { Center = new Point(Diameter / 2, Diameter / 2), RadiusX = radius, RadiusY = radius },
        };
        _arc.Stroke = _ink;
        _arc.StrokeThickness = Thickness;
        _arc.StrokeStartLineCap = PenLineCap.Round;
        _arc.StrokeEndLineCap = PenLineCap.Round;
        _arc.HorizontalAlignment = HorizontalAlignment.Left;
        _arc.VerticalAlignment = VerticalAlignment.Top;
        var geometry = new PathGeometry();
        _figure.Segments.Add(_segment);
        geometry.Figures.Add(_figure);
        _arc.Data = geometry;

        _value = Ui.Text(26, "ZwText", Ui.Mono, Microsoft.UI.Text.FontWeights.SemiBold);
        _value.HorizontalAlignment = HorizontalAlignment.Center;
        _value.TextAlignment = TextAlignment.Center;
        _value.Inlines.Add(_whole);
        _value.Inlines.Add(_separator);
        _value.Inlines.Add(_fraction);
        _unit = Ui.Text(10, "ZwMuted", Ui.Sans, Microsoft.UI.Text.FontWeights.SemiBold, 40);
        _unit.HorizontalAlignment = HorizontalAlignment.Center;
        _unit.TextAlignment = TextAlignment.Center;
        _mode = Ui.Text(10.5, "ZwText", Ui.Sans, Microsoft.UI.Text.FontWeights.Bold, 140);
        _mode.Foreground = _ink;
        _mode.HorizontalAlignment = HorizontalAlignment.Center;
        _mode.TextAlignment = TextAlignment.Center;
        _mode.Margin = new Thickness(0, 5, 0, 0);

        _center = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            IsHitTestVisible = false,
        };
        _center.Children.Add(_value);
        _center.Children.Add(_unit);
        _center.Children.Add(_mode);

        Children.Add(track);
        Children.Add(_arc);
        Children.Add(_center);
        ToolTipService.SetToolTip(this, _tip);
        PointerPressed += (_, _) => _tip.IsOpen = false;   // a click (or the menu that follows a right click) is not a moment for a tooltip
        ProtectedCursor = Microsoft.UI.Input.InputSystemCursor.Create(Microsoft.UI.Input.InputSystemCursorShape.Hand);
        Draw(0);
    }

    /// <summary>The texts are written again at the next update (the language may have changed).</summary>
    public void Reset()
    {
        _local = null;
        _valueText = "";
        _unitText = "";
    }

    public void Apply(MonitorSnapshot s, bool local, bool busy)
    {
        (string value, string unit) = BarFormat.Rate(s.DlMbps, Lang.Culture);
        if (value != _valueText)
        {
            _valueText = value;
            SetNumber(value);
        }
        if (unit != _unitText)
        {
            _unitText = unit;
            _unit.Text = unit;
        }

        bool first = _local == null;
        if (_local != local)
        {
            _local = local;
            Fx.Tint(_ink, Palette.Col(local ? "ZwRed" : "ZwGreen"), first ? 0 : 350);
            _mode.Text = Lang.T(local ? "bar.local" : "bar.internet");
        }

        // cut: the whole ring is red; else it shows the download speed against a round speed that follows what the line really does
        double max = BarFormat.DialMax(s.HistDl, s.DlMbps, s.LinkMbps);
        MoveTo(local ? 1.0 : BarFormat.DialFraction(s.DlMbps, max), !first);

        if (_busy != busy)
        {
            _busy = busy;
            Pulse(busy);
        }
        string tip = Readings.ModeTip(s, local) + "\n" + Lang.Tf("tip.dial", ZerkiWatch.Core.Formatting.Units.FormatMbps(max, Lang.Culture) + " Mbps");
        if (!Equals(_tip.Content, tip)) _tip.Content = tip;
    }

    /// <summary>"56,5" as 56 + a small comma + 5: in a monospace font a comma has the room of a digit, which looks like a hole.</summary>
    private void SetNumber(string text)
    {
        int cut = -1;
        for (int i = 0; i < text.Length; i++)
        {
            if (!char.IsDigit(text[i]))
            {
                cut = i;
                break;
            }
        }
        if (cut < 0)
        {
            _whole.Text = text;
            _separator.Text = "";
            _fraction.Text = "";
            return;
        }
        _whole.Text = text.Substring(0, cut);
        _separator.Text = text.Substring(cut, 1);
        _fraction.Text = text.Substring(cut + 1);
    }

    private void Draw(double fraction)
    {
        double f = Math.Max(0, Math.Min(1, fraction));
        double c = Diameter / 2;
        double r = (Diameter - Thickness) / 2;
        double angle = Math.Min(359.9, f * 360.0) * Math.PI / 180.0;
        _arc.Visibility = f < 0.004 ? Visibility.Collapsed : Visibility.Visible;
        _figure.StartPoint = new Point(c, Thickness / 2);
        _segment.Point = new Point(c + r * Math.Sin(angle), c - r * Math.Cos(angle));
        _segment.Size = new Size(r, r);
        _segment.IsLargeArc = angle > Math.PI;
        _segment.SweepDirection = SweepDirection.Clockwise;
    }

    /// <summary>The arc moves smoothly to its new length (a few images per second are enough, and nothing runs once it has arrived).</summary>
    private void MoveTo(double target, bool animate)
    {
        _to = target;
        if (!animate || Math.Abs(target - _shown) < 0.002)
        {
            StopMoving();
            _shown = target;
            Draw(target);
            return;
        }
        _from = _shown;
        _started = Stopwatch.GetTimestamp();
        if (!_animating)
        {
            _animating = true;
            CompositionTarget.Rendering += OnFrame;
        }
    }

    private void OnFrame(object? sender, object e)
    {
        double t = (Stopwatch.GetTimestamp() - _started) * 1000.0 / Stopwatch.Frequency / AnimationMs;
        if (t >= 1)
        {
            StopMoving();
            _shown = _to;
            Draw(_to);
            return;
        }
        double ease = 1 - Math.Pow(1 - t, 3);
        _shown = _from + (_to - _from) * ease;
        Draw(_shown);
    }

    private void StopMoving()
    {
        if (!_animating) return;
        _animating = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    /// <summary>While the firewall is being changed the middle of the dial blinks softly.</summary>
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
                Storyboard.SetTarget(animation, _center);
                Storyboard.SetTargetProperty(animation, "Opacity");
                _pulse = new Storyboard();
                _pulse.Children.Add(animation);
                _pulse.Begin();
            }
            else if (!on && _pulse != null)
            {
                _pulse.Stop();
                _pulse = null;
                _center.Opacity = 1;
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("dial pulse", ex);
        }
    }
}

/// <summary>A number followed by its unit in one line of text: the unit is smaller and softer, on the same baseline.</summary>
internal sealed class NumberLine
{
    private readonly Run _number = new();
    private readonly Run _unit = new();
    private readonly string _gap;
    private string _numberText = "";
    private string _unitText = "";

    /// <param name="numberBrush">Key of the color of the number (App.xaml).</param>
    /// <param name="gap">What separates the number from its unit (a thin space, or nothing for a percent).</param>
    public NumberLine(double size, string numberBrush, double unitSize, string gap)
    {
        _gap = gap;
        Block = Ui.Text(size, numberBrush, Ui.Mono, Microsoft.UI.Text.FontWeights.SemiBold);
        _unit.FontFamily = Ui.Sans;
        _unit.FontSize = unitSize;
        _unit.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        _unit.CharacterSpacing = 40;
        _unit.Foreground = Palette.Brush("ZwMuted");
        _number.Text = "0";   // a line of text that is still empty may have no height: the window is measured before the first numbers arrive
        Block.Inlines.Add(_number);
        Block.Inlines.Add(_unit);
    }

    public TextBlock Block { get; }

    public void Set(string number, string unit)
    {
        if (number != _numberText)
        {
            _numberText = number;
            _number.Text = number;
        }
        if (unit != _unitText)
        {
            _unitText = unit;
            _unit.Text = unit.Length == 0 ? "" : _gap + unit;
        }
    }
}

/// <summary>One of the four boxes under the dial: a label, a number and, below, a curve or a meter. It lights up under the mouse and explains itself in a tooltip.</summary>
internal abstract class CellView : Grid
{
    protected const double StripHeight = 12;
    private readonly ToolTip _tip = Ui.NewTip();

    protected CellView()
    {
        Background = Palette.Brush("ZwCell");
        CornerRadius = new CornerRadius(12);
        Padding = new Thickness(10, 8, 10, 8);
        RowSpacing = 3;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(StripHeight) });
        PointerEntered += (_, _) => Background = Palette.Brush("ZwCellHover");
        PointerExited += (_, _) => Background = Palette.Brush("ZwCell");
        ToolTipService.SetToolTip(this, _tip);
        PointerPressed += (_, _) => _tip.IsOpen = false;   // a click (or the menu that follows a right click) is not a moment for a tooltip
    }

    public abstract void Apply(MonitorSnapshot s);

    protected void SetTip(string text)
    {
        if (!Equals(_tip.Content, text)) _tip.Content = text;
    }
}

/// <summary>Download or upload: the number in the color of the arrow, and the last seconds as a small curve.</summary>
internal sealed class RateCell : CellView
{
    private readonly bool _down;
    private readonly NumberLine _line;
    private readonly Sparkline _curve;

    public RateCell(bool down)
    {
        _down = down;
        string accent = down ? "ZwDl" : "ZwUl";
        var label = Ui.Text(9.5, accent, Ui.Sans, Microsoft.UI.Text.FontWeights.SemiBold, 60);
        label.Text = (down ? "↓ " : "↑ ") + Lang.T(down ? "widget.recv" : "widget.send").ToUpper(Lang.Culture);
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.HorizontalAlignment = HorizontalAlignment.Left;

        _line = new NumberLine(15, accent, 9.5, "\u2002");
        _line.Block.HorizontalAlignment = HorizontalAlignment.Left;

        _curve = new Sparkline { Height = StripHeight, Capacity = 40, Thickness = 1.5 };
        _curve.SetColor(Palette.Col(accent));

        SetRow(label, 0);
        SetRow(_line.Block, 1);
        SetRow(_curve, 2);
        Children.Add(label);
        Children.Add(_line.Block);
        Children.Add(_curve);
    }

    public override void Apply(MonitorSnapshot s)
    {
        (string value, string unit) = BarFormat.Rate(_down ? s.DlMbps : s.UlMbps, Lang.Culture);
        _line.Set(value, unit);
        _curve.SetData(_down ? s.HistDl : s.HistUl, 1);
        SetTip(Readings.RateTip(s));
    }
}

/// <summary>Processor or memory: a whole percent and a thin meter that turns amber and red when it gets full.</summary>
internal sealed class GaugeCell : CellView
{
    private readonly GaugeKind _kind;
    private readonly TextBlock _label;
    private readonly NumberLine _line;
    private readonly Border _fill;
    private readonly ScaleTransform _grow = new() { ScaleX = 0 };
    private string _labelText = "";
    private double _shown;
    private bool _first = true;

    public GaugeCell(GaugeKind kind)
    {
        _kind = kind;
        _label = Ui.Text(9.5, "ZwMuted", Ui.Sans, Microsoft.UI.Text.FontWeights.SemiBold, 60);
        _label.HorizontalAlignment = HorizontalAlignment.Left;
        _label.Text = kind == GaugeKind.Cpu ? "CPU" : "RAM";   // same reason: the first measure must already have its height
        _line = new NumberLine(15, "ZwText", 9.5, "");
        _line.Block.HorizontalAlignment = HorizontalAlignment.Left;

        _fill = new Border
        {
            CornerRadius = new CornerRadius(2),
            Background = Palette.Brush("ZwGreen"),
            RenderTransformOrigin = new Point(0, 0.5),
            RenderTransform = _grow,
        };
        var meter = new Grid { Height = 4, VerticalAlignment = VerticalAlignment.Center };
        meter.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = Palette.Brush("ZwTrack") });
        meter.Children.Add(_fill);

        SetRow(_label, 0);
        SetRow(_line.Block, 1);
        SetRow(meter, 2);
        Children.Add(_label);
        Children.Add(_line.Block);
        Children.Add(meter);
    }

    public override void Apply(MonitorSnapshot s)
    {
        (string label, double percent, string tip) = Readings.Gauge(_kind, s);
        if (label != _labelText)
        {
            _labelText = label;
            _label.Text = label;
        }
        _line.Set(BarFormat.Percent(percent, Lang.Culture), percent < 0 ? "" : "%");
        _line.Block.Foreground = percent < 0 ? Palette.Brush("ZwMuted") : Palette.Brush(percent >= 85 ? "ZwRed" : "ZwText");

        double fraction = BarFormat.Fraction(percent);
        _fill.Background = percent < 0 ? Palette.Brush("ZwMuted") : Palette.LoadBrush(percent);
        Fx.Move(_grow, "ScaleX", _shown, fraction, _first ? 0 : 500, v => _grow.ScaleX = v);
        _shown = fraction;
        _first = false;
        SetTip(tip);
    }
}

/// <summary>
/// The desktop widget: a square with the dial (speed received, INTERNET or LOCAL) and four boxes under it:
/// speed received and sent with their curves, processor and memory with their meters.
/// </summary>
internal sealed class WidgetView : Grid
{
    /// <summary>Width of the whole widget, in layout units.</summary>
    public const double FullWidth = 230;
    private const double Inset = 16;
    private const double Gap = 12;

    private readonly DialView _dial = new();
    private readonly Grid _cells = new() { ColumnSpacing = 8, RowSpacing = 8 };
    private readonly List<CellView> _list = new();

    public WidgetView()
    {
        Width = FullWidth;
        CornerRadius = new CornerRadius(8);
        BorderThickness = new Thickness(1);
        BorderBrush = Palette.Brush("ZwBarBorder");
        Padding = new Thickness(Inset);
        var gradient = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        gradient.GradientStops.Add(new GradientStop { Color = Palette.Col("ZwBarTop"), Offset = 0 });
        gradient.GradientStops.Add(new GradientStop { Color = Palette.Col("ZwBarBottom"), Offset = 1 });
        Background = gradient;

        _cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _cells.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _cells.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _dial.HorizontalAlignment = HorizontalAlignment.Center;
        var stack = new StackPanel { Spacing = Gap };
        stack.Children.Add(_dial);
        stack.Children.Add(_cells);
        Children.Add(stack);
        Configure();
    }

    /// <summary>(Re)builds the four boxes: also used when the language changes, since the labels are measured here.</summary>
    public void Configure()
    {
        _cells.Children.Clear();
        _list.Clear();
        Place(new RateCell(true), 0, 0);
        Place(new RateCell(false), 0, 1);
        Place(new GaugeCell(GaugeKind.Cpu), 1, 0);
        Place(new GaugeCell(GaugeKind.Ram), 1, 1);
        _dial.Reset();
    }

    private void Place(CellView cell, int row, int column)
    {
        Grid.SetRow(cell, row);
        Grid.SetColumn(cell, column);
        _cells.Children.Add(cell);
        _list.Add(cell);
    }

    public void Update(MonitorSnapshot s, bool local, bool busy)
    {
        _dial.Apply(s, local, busy);
        foreach (CellView cell in _list) cell.Apply(s);
    }

    /// <summary>True when a click at this place (in layout units of the widget) is on the dial, which works as a button.</summary>
    public bool InDial(double x, double y)
    {
        double cx = FullWidth / 2;
        double cy = BorderThickness.Top + Padding.Top + DialView.Diameter / 2;
        double dx = x - cx;
        double dy = y - cy;
        double reach = DialView.Diameter / 2 + 4;
        return dx * dx + dy * dy <= reach * reach;
    }
}
