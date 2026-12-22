using System;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using ZerkiWatch.Core.Remote;
using Shapes = Microsoft.UI.Xaml.Shapes;

namespace ZerkiWatch.Controls;

/// <summary>
/// A QR code: dark modules on a white square with the quiet border that readers need. It is one single shape (no thin lines between the modules),
/// and each module is a whole number of screen pixels, so the edges stay sharp on every screen.
/// </summary>
public sealed class QrView : Grid
{
    private const int Quiet = 4;
    private readonly Shapes.Path _modules = new();
    private QrMatrix? _matrix;
    private double _target = 200;
    private double _drawnScale;
    private bool _watching;

    public QrView()
    {
        Background = new SolidColorBrush(Colors.White);
        CornerRadius = new CornerRadius(8);
        _modules.Fill = new SolidColorBrush(Colors.Black);
        _modules.HorizontalAlignment = HorizontalAlignment.Left;
        _modules.VerticalAlignment = VerticalAlignment.Top;
        Children.Add(_modules);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Loaded += (_, _) =>
        {
            if (XamlRoot != null && !_watching)
            {
                _watching = true;
                XamlRoot.Changed += OnRootChanged;
            }
            Draw();
        };
        Unloaded += (_, _) =>
        {
            if (_watching && XamlRoot != null) XamlRoot.Changed -= OnRootChanged;
            _watching = false;
        };
    }

    /// <summary>The code to show (null hides the square) and about how many layout units wide the whole square should be.</summary>
    public void Show(QrMatrix? matrix, double target)
    {
        _matrix = matrix;
        _target = target;
        _drawnScale = 0;
        Draw();
    }

    private void OnRootChanged(XamlRoot sender, XamlRootChangedEventArgs args)
    {
        // the screen was changed (another zoom, another monitor): the modules are measured again in screen pixels
        double scale = sender.RasterizationScale;
        if (Math.Abs(scale - _drawnScale) > 0.001) Draw();
    }

    private void Draw()
    {
        QrMatrix? m = _matrix;
        if (m == null)
        {
            Visibility = Visibility.Collapsed;
            _modules.Data = null;
            return;
        }
        Visibility = Visibility.Visible;
        double scale = XamlRoot != null ? XamlRoot.RasterizationScale : 1.0;
        if (scale < 1) scale = 1;
        _drawnScale = scale;
        int across = m.Size + 2 * Quiet;
        double pixels = Math.Max(2, Math.Floor(_target * scale / across));   // whole screen pixels for one module
        double cell = pixels / scale;
        double side = across * cell;
        Width = side;
        Height = side;
        _modules.Margin = new Thickness(Quiet * cell, Quiet * cell, 0, 0);

        var geometry = new PathGeometry { FillRule = FillRule.Nonzero };
        foreach ((int row, int column, int length) in m.Runs())
        {
            double x = column * cell;
            double y = row * cell;
            double w = length * cell;
            var figure = new PathFigure { StartPoint = new Point(x, y), IsClosed = true, IsFilled = true };
            figure.Segments.Add(new LineSegment { Point = new Point(x + w, y) });
            figure.Segments.Add(new LineSegment { Point = new Point(x + w, y + cell) });
            figure.Segments.Add(new LineSegment { Point = new Point(x, y + cell) });
            geometry.Figures.Add(figure);
        }
        _modules.Data = geometry;
    }
}
