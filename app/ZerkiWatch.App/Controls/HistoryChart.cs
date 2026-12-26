using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace ZerkiWatch.Controls;

/// <summary>One curve of a chart: its values, a negative value meaning "nothing was measured" (the curve is cut there).</summary>
public sealed class ChartLine
{
    public ChartLine(string name, IReadOnlyList<double> values, Color color, bool filled)
    {
        Name = name;
        Values = values;
        Color = color;
        Filled = filled;
    }

    public string Name { get; }

    public IReadOnlyList<double> Values { get; }

    public Color Color { get; }

    /// <summary>A soft fill under the curve.</summary>
    public bool Filled { get; }
}

/// <summary>Everything a chart shows: the curves, the scale on the left, the times under it and the texts of the little window that follows the mouse.</summary>
public sealed class ChartModel
{
    public IReadOnlyList<ChartLine> Lines { get; init; } = Array.Empty<ChartLine>();

    /// <summary>Number of points of every curve.</summary>
    public int Count { get; init; }

    /// <summary>The value at the top of the chart.</summary>
    public double Max { get; init; } = 1;

    /// <summary>The values of the horizontal lines (0 included).</summary>
    public IReadOnlyList<double> Ticks { get; init; } = Array.Empty<double>();

    public Func<double, string> YLabel { get; init; } = v => v.ToString("0");

    /// <summary>The points that carry a time under the chart.</summary>
    public IReadOnlyList<(int Index, string Text)> XLabels { get; init; } = Array.Empty<(int Index, string Text)>();

    /// <summary>The title of the little window for a point.</summary>
    public Func<int, string> TimeText { get; init; } = i => "";

    /// <summary>A value as the little window shows it.</summary>
    public Func<ChartLine, double, string> ValueText { get; init; } = (line, v) => v.ToString("0");

    /// <summary>Shown in the middle of the chart when no curve has a single point.</summary>
    public string EmptyText { get; init; } = "";
}

/// <summary>
/// A chart of curves over time: horizontal lines with their scale, curves cut where nothing was measured, a soft fill under the first ones,
/// and, under the mouse, a vertical line with a dot on each curve and a little window with the time and the values.
/// </summary>
public sealed class HistoryChart : Grid
{
    private const double LeftPad = 48;
    private const double RightPad = 12;
    private const double TopPad = 10;
    private const double BottomPad = 26;

    // fine lines laid over the card: white on a dark theme, black on the light one
    private static Color GridColor => Palette.Overlay(0x1F);
    private static Color AxisColor => Palette.Overlay(0x47);

    private readonly Canvas _canvas = new();
    private readonly Canvas _overlay = new();
    private readonly Line _cursor = new();
    private readonly Border _tip = new();
    private readonly TextBlock _tipTime = new();
    private readonly StackPanel _tipRows = new();
    private readonly List<Ellipse> _dots = new();
    private readonly List<TextBlock> _tipValues = new();
    private ChartModel _model = new();
    private double _left;
    private double _right;
    private double _top;
    private double _bottom;
    private double _preview = -1;

    public HistoryChart()
    {
        // a see-through background: the mouse is also seen over the empty parts of the chart
        Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
        _overlay.IsHitTestVisible = false;
        Children.Add(_canvas);
        Children.Add(_overlay);

        _cursor.Stroke = new SolidColorBrush(Palette.Overlay(0x66));
        _cursor.StrokeThickness = 1;
        _cursor.Visibility = Visibility.Collapsed;
        _overlay.Children.Add(_cursor);

        _tip.Background = new SolidColorBrush(Palette.Alpha(Palette.Col("ZwBarTop"), 0xF4));
        _tip.BorderBrush = Palette.Brush("ZwBarBorder");
        _tip.BorderThickness = new Thickness(1);
        _tip.CornerRadius = new CornerRadius(9);
        _tip.Padding = new Thickness(12, 8, 12, 9);
        _tip.Visibility = Visibility.Collapsed;
        _tipTime.FontSize = 12;
        _tipTime.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        _tipTime.Foreground = Palette.Brush("ZwText");
        _tipRows.Spacing = 3;
        var content = new StackPanel { Spacing = 5 };
        content.Children.Add(_tipTime);
        content.Children.Add(_tipRows);
        _tip.Child = content;
        _overlay.Children.Add(_tip);

        SizeChanged += (_, _) => Redraw();
        PointerMoved += OnMoved;
        PointerExited += (_, _) => HideHover();
    }

    public void Set(ChartModel model)
    {
        _model = model;
        BuildTip();
        Redraw();
    }

    /// <summary>Shows the window of the hover at a place of the chart (0 = left, 1 = right), as if the mouse were there. Used to photograph it.</summary>
    public void PreviewHover(double fraction)
    {
        _preview = Math.Max(0, Math.Min(1, fraction));
        Redraw();
    }

    private void BuildTip()
    {
        foreach (Ellipse d in _dots) _overlay.Children.Remove(d);
        _dots.Clear();
        _tipRows.Children.Clear();
        _tipValues.Clear();
        foreach (ChartLine line in _model.Lines)
        {
            _dots.Add(new Ellipse
            {
                Width = 9,
                Height = 9,
                Fill = new SolidColorBrush(line.Color),
                Stroke = Palette.Brush("ZwCard"),
                StrokeThickness = 2,
                Visibility = Visibility.Collapsed,
            });
            _overlay.Children.Add(_dots[_dots.Count - 1]);

            var row = new Grid { ColumnSpacing = 16 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = new TextBlock { FontSize = 12, Foreground = Palette.Brush("ZwMuted") };
            name.Inlines.Add(new Run { Text = "\u25CF ", Foreground = new SolidColorBrush(line.Color) });
            name.Inlines.Add(new Run { Text = line.Name });
            var value = new TextBlock { FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = Palette.Brush("ZwText"), TextAlignment = TextAlignment.Right };
            SetColumn(value, 1);
            row.Children.Add(name);
            row.Children.Add(value);
            _tipRows.Children.Add(row);
            _tipValues.Add(value);
        }
        // the window stays above the dots
        _overlay.Children.Remove(_tip);
        _overlay.Children.Add(_tip);
    }

    private double X(int index)
    {
        int n = _model.Count;
        return n <= 1 ? _left : _left + (_right - _left) * index / (n - 1);
    }

    private double Y(double value)
    {
        double f = _model.Max > 0 ? value / _model.Max : 0;
        return _bottom - (_bottom - _top) * Math.Max(0, Math.Min(1, f));
    }

    private void Redraw()
    {
        _canvas.Children.Clear();
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 100 || h < 70)
        {
            HideHover();
            return;
        }
        _left = LeftPad;
        _right = w - RightPad;
        _top = TopPad;
        _bottom = h - BottomPad;
        ChartModel m = _model;

        // horizontal lines and their scale
        foreach (double tick in m.Ticks)
        {
            double y = Math.Floor(Y(tick)) + 0.5;
            _canvas.Children.Add(new Line
            {
                X1 = _left,
                X2 = _right,
                Y1 = y,
                Y2 = y,
                StrokeThickness = 1,
                Stroke = new SolidColorBrush(tick <= 0 ? AxisColor : GridColor),
            });
            var label = new TextBlock { Text = m.YLabel(tick), FontSize = 11, Foreground = Palette.Brush("ZwMuted"), Width = LeftPad - 10, TextAlignment = TextAlignment.Right };
            Canvas.SetLeft(label, 0);
            Canvas.SetTop(label, y - 8);
            _canvas.Children.Add(label);
        }

        // times under the chart
        foreach ((int index, string text) in m.XLabels)
        {
            if (index < 0 || index >= m.Count) continue;
            double x = X(index);
            double left = x - 34;
            if (left < 0 || left + 68 > w) continue;
            var label = new TextBlock { Text = text, FontSize = 11, Foreground = Palette.Brush("ZwMuted"), Width = 68, TextAlignment = TextAlignment.Center };
            Canvas.SetLeft(label, left);
            Canvas.SetTop(label, _bottom + 6);
            _canvas.Children.Add(label);
            _canvas.Children.Add(new Line
            {
                X1 = Math.Floor(x) + 0.5,
                X2 = Math.Floor(x) + 0.5,
                Y1 = _bottom,
                Y2 = _bottom + 4,
                StrokeThickness = 1,
                Stroke = new SolidColorBrush(AxisColor),
            });
        }

        // the curves: the fills first, so that no line is hidden under one
        bool any = false;
        foreach (ChartLine line in m.Lines)
        {
            if (line.Filled) DrawLine(line, true);
        }
        foreach (ChartLine line in m.Lines)
        {
            if (DrawLine(line, false)) any = true;
        }

        if (!any && m.EmptyText.Length > 0)
        {
            var empty = new TextBlock { Text = m.EmptyText, FontSize = 12.5, Foreground = Palette.Brush("ZwMuted"), Width = Math.Max(10, _right - _left), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
            Canvas.SetLeft(empty, _left);
            Canvas.SetTop(empty, (_top + _bottom) / 2 - 10);
            _canvas.Children.Add(empty);
        }

        if (_preview >= 0 && m.Count > 1) ShowAt((int)Math.Round(_preview * (m.Count - 1)));
        else HideHover();
    }

    /// <summary>Draws the curve (or only its fill). Returns true when there is at least one point.</summary>
    private bool DrawLine(ChartLine line, bool fillOnly)
    {
        int n = Math.Min(_model.Count, line.Values.Count);
        var stroke = new PathGeometry();
        var area = new PathGeometry();
        var lonely = new List<Point>();
        bool any = false;
        int i = 0;
        while (i < n)
        {
            while (i < n && line.Values[i] < 0) i++;
            if (i >= n) break;
            int start = i;
            while (i < n && line.Values[i] >= 0) i++;
            int end = i - 1;
            any = true;
            if (end == start)
            {
                lonely.Add(new Point(X(start), Y(line.Values[start])));
                continue;
            }
            var figure = new PathFigure { StartPoint = new Point(X(start), Y(line.Values[start])), IsClosed = false, IsFilled = false };
            var points = new PolyLineSegment();
            for (int k = start + 1; k <= end; k++) points.Points.Add(new Point(X(k), Y(line.Values[k])));
            figure.Segments.Add(points);
            stroke.Figures.Add(figure);

            var cover = new PathFigure { StartPoint = new Point(X(start), _bottom), IsClosed = true, IsFilled = true };
            var edge = new PolyLineSegment();
            for (int k = start; k <= end; k++) edge.Points.Add(new Point(X(k), Y(line.Values[k])));
            edge.Points.Add(new Point(X(end), _bottom));
            cover.Segments.Add(edge);
            area.Figures.Add(cover);
        }
        if (!any) return false;

        if (fillOnly)
        {
            if (area.Figures.Count > 0) _canvas.Children.Add(new Path { Data = area, Fill = AreaBrush(line.Color) });
            return true;
        }
        if (stroke.Figures.Count > 0)
        {
            _canvas.Children.Add(new Path
            {
                Data = stroke,
                Stroke = new SolidColorBrush(line.Color),
                StrokeThickness = 1.8,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
            });
        }
        foreach (Point p in lonely)
        {
            var dot = new Ellipse { Width = 4, Height = 4, Fill = new SolidColorBrush(line.Color) };
            Canvas.SetLeft(dot, p.X - 2);
            Canvas.SetTop(dot, p.Y - 2);
            _canvas.Children.Add(dot);
        }
        return true;
    }

    private static Brush AreaBrush(Color color)
    {
        var gradient = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        gradient.GradientStops.Add(new GradientStop { Color = Palette.Alpha(color, 0x66), Offset = 0 });
        gradient.GradientStops.Add(new GradientStop { Color = Palette.Alpha(color, 0x04), Offset = 1 });
        return gradient;
    }

    private void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        double w = ActualWidth;
        if (_model.Count < 2 || w < 100) return;
        double x = e.GetCurrentPoint(this).Position.X;
        if (x < _left - 8 || x > _right + 8)
        {
            HideHover();
            return;
        }
        int index = (int)Math.Round((x - _left) / (_right - _left) * (_model.Count - 1));
        ShowAt(Math.Max(0, Math.Min(_model.Count - 1, index)));
    }

    private void ShowAt(int index)
    {
        ChartModel m = _model;
        double w = ActualWidth;
        if (m.Count < 2 || index < 0 || index >= m.Count || w < 100) return;
        bool any = false;
        double x = X(index);
        for (int k = 0; k < m.Lines.Count; k++)
        {
            ChartLine line = m.Lines[k];
            double v = index < line.Values.Count ? line.Values[index] : -1;
            if (v >= 0)
            {
                any = true;
                Canvas.SetLeft(_dots[k], x - 4.5);
                Canvas.SetTop(_dots[k], Y(v) - 4.5);
                _dots[k].Visibility = Visibility.Visible;
                _tipValues[k].Text = m.ValueText(line, v);
                _tipValues[k].Foreground = Palette.Brush("ZwText");
            }
            else
            {
                _dots[k].Visibility = Visibility.Collapsed;
                _tipValues[k].Text = "--";
                _tipValues[k].Foreground = Palette.Brush("ZwMuted");
            }
        }
        if (!any)
        {
            HideHover();
            return;
        }
        _cursor.X1 = x;
        _cursor.X2 = x;
        _cursor.Y1 = _top;
        _cursor.Y2 = _bottom;
        _cursor.Visibility = Visibility.Visible;

        _tipTime.Text = m.TimeText(index);
        _tip.Visibility = Visibility.Visible;
        _tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Size size = _tip.DesiredSize;
        double left = x + 16;
        if (left + size.Width > w - 4) left = x - 16 - size.Width;
        Canvas.SetLeft(_tip, Math.Max(4, left));
        Canvas.SetTop(_tip, _top + 4);
    }

    private void HideHover()
    {
        _cursor.Visibility = Visibility.Collapsed;
        _tip.Visibility = Visibility.Collapsed;
        foreach (Ellipse d in _dots) d.Visibility = Visibility.Collapsed;
    }
}
