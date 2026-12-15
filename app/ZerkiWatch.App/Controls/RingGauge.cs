using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace ZerkiWatch.Controls;

/// <summary>A circular gauge (0 to 100 %) with a text in the middle.</summary>
public sealed class RingGauge : Grid
{
    private readonly double _size;
    private readonly double _thickness;
    private readonly Path _track = new();
    private readonly Path _arc = new();
    private readonly PathFigure _figure = new();
    private readonly ArcSegment _segment = new();
    private readonly TextBlock _value = new();
    private readonly TextBlock _caption = new();

    public RingGauge(double size, double thickness)
    {
        _size = size;
        _thickness = thickness;
        Width = size;
        Height = size;

        // same center and same radius as the arc (a shape with a stroke is drawn inside its box, so an Ellipse with a margin would be too small)
        _track.Stroke = Palette.Brush("ZwTrack");
        _track.StrokeThickness = thickness;
        _track.HorizontalAlignment = HorizontalAlignment.Left;
        _track.VerticalAlignment = VerticalAlignment.Top;
        double radius = (size - thickness) / 2;
        _track.Data = new EllipseGeometry { Center = new Point(size / 2, size / 2), RadiusX = radius, RadiusY = radius };

        _arc.StrokeThickness = thickness;
        _arc.StrokeStartLineCap = PenLineCap.Round;
        _arc.StrokeEndLineCap = PenLineCap.Round;
        _arc.HorizontalAlignment = HorizontalAlignment.Left;
        _arc.VerticalAlignment = VerticalAlignment.Top;
        var geometry = new PathGeometry();
        _figure.Segments.Add(_segment);
        geometry.Figures.Add(_figure);
        _arc.Data = geometry;

        _value.FontSize = size * 0.22;
        _value.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        _value.HorizontalAlignment = HorizontalAlignment.Center;
        _value.Foreground = Palette.Brush("ZwText");
        _caption.FontSize = 11.5;
        _caption.HorizontalAlignment = HorizontalAlignment.Center;
        _caption.Foreground = Palette.Brush("ZwMuted");
        var center = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        center.Children.Add(_value);
        center.Children.Add(_caption);

        Children.Add(_track);
        Children.Add(_arc);
        Children.Add(center);
        Set(0, "", "", Palette.Brush("ZwGreen"));
    }

    public void Set(double percent, string valueText, string caption, Brush color)
    {
        double p = Math.Max(0, Math.Min(100, percent));
        double c = _size / 2;
        double r = (_size - _thickness) / 2;
        double angle = Math.Min(359.9, p / 100.0 * 360.0) * Math.PI / 180.0;
        _arc.Visibility = p < 0.4 ? Visibility.Collapsed : Visibility.Visible;
        _figure.StartPoint = new Point(c, _thickness / 2);
        _segment.Point = new Point(c + r * Math.Sin(angle), c - r * Math.Cos(angle));
        _segment.Size = new Size(r, r);
        _segment.IsLargeArc = angle > Math.PI;
        _segment.SweepDirection = SweepDirection.Clockwise;
        _arc.Stroke = color;
        _value.Text = valueText;
        _caption.Text = caption;
    }
}
