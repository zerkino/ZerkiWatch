using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace ZerkiWatch.Controls;

/// <summary>A small curve with a soft fill under it (last samples, newest on the right).</summary>
public sealed class Sparkline : Grid
{
    private readonly Polygon _fill = new();
    private readonly Polyline _line = new();
    private IReadOnlyList<double> _values = Array.Empty<double>();
    private double _floor = 1;

    public Sparkline()
    {
        _line.StrokeThickness = 2;
        _line.StrokeLineJoin = PenLineJoin.Round;
        _line.StrokeStartLineCap = PenLineCap.Round;
        _line.StrokeEndLineCap = PenLineCap.Round;
        Children.Add(_fill);
        Children.Add(_line);
        SizeChanged += (_, _) => Redraw();
    }

    /// <summary>How many samples fill the whole width (a shorter history starts on the right).</summary>
    public int Capacity { get; set; } = 40;

    /// <summary>Thickness of the line (2 by default; the floating bar uses a thinner one).</summary>
    public double Thickness
    {
        get => _line.StrokeThickness;
        set => _line.StrokeThickness = value;
    }

    public void SetColor(Color color)
    {
        _line.Stroke = new SolidColorBrush(color);
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        g.GradientStops.Add(new GradientStop { Color = Palette.Alpha(color, 0x58), Offset = 0 });
        g.GradientStops.Add(new GradientStop { Color = Palette.Alpha(color, 0x00), Offset = 1 });
        _fill.Fill = g;
    }

    /// <param name="floor">The curve is never scaled below this value (so that a few kbps do not look like a storm).</param>
    public void SetData(IReadOnlyList<double> values, double floor = 1)
    {
        _values = values;
        _floor = floor;
        Redraw();
    }

    private void Redraw()
    {
        double w = ActualWidth;
        double h = ActualHeight;
        int n = _values.Count;
        if (w < 4 || h < 4 || n < 2)
        {
            _line.Points = new PointCollection();
            _fill.Points = new PointCollection();
            return;
        }
        double max = _floor;
        foreach (double v in _values) if (v > max) max = v;
        max *= 1.12;
        const double pad = 2;
        double step = w / Math.Max(1, Capacity - 1);
        var pts = new PointCollection();
        for (int i = 0; i < n; i++)
        {
            double x = w - (n - 1 - i) * step;
            double y = h - pad - (h - 2 * pad) * Math.Min(1.0, Math.Max(0.0, _values[i] / max));
            pts.Add(new Point(x, y));
        }
        _line.Points = pts;
        var area = new PointCollection();
        area.Add(new Point(pts[0].X, h));
        foreach (Point p in pts) area.Add(p);
        area.Add(new Point(pts[n - 1].X, h));
        _fill.Points = area;
    }
}
