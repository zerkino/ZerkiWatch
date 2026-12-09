using System;
using System.Collections.Generic;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.System;

namespace ZerkiWatch.Controls;

/// <summary>
/// The big round power button: green ring while Internet is on, red ring while it is cut,
/// a turning arc while the firewall is being changed. Click, Enter and Space raise <see cref="Clicked"/>.
/// </summary>
public sealed class PowerSwitch : UserControl
{
    private const double Thickness = 10;

    private readonly Grid _root = new();
    private readonly Ellipse _ringOn = new();
    private readonly Ellipse _ringCut = new();
    private readonly Ellipse _glowOn = new();
    private readonly Ellipse _glowCut = new();
    private readonly Ellipse _spinner = new();
    private readonly Viewbox _icon = new();
    private readonly Path _iconOn;
    private readonly Path _iconCut;
    private readonly RotateTransform _spin = new();
    private readonly ScaleTransform _scale = new() { ScaleX = 1, ScaleY = 1 };
    private readonly List<Storyboard> _running = new();
    private Storyboard? _spinBoard;
    private bool _first = true;
    private bool _switching;

    public PowerSwitch()
    {
        Width = 200;
        Height = 200;
        IsTabStop = true;
        UseSystemFocusVisuals = true;

        var track = new Ellipse
        {
            Stroke = Palette.Brush("ZwTrack"),
            StrokeThickness = Thickness,
            Margin = new Thickness(Thickness / 2 + 2),
        };

        Glow(_glowOn, "ZwGreen");
        Glow(_glowCut, "ZwRed");
        Ring(_ringOn, "ZwGreen");
        Ring(_ringCut, "ZwRed");

        _spinner.Stroke = Palette.Brush("ZwText");
        _spinner.StrokeThickness = Thickness;
        _spinner.StrokeStartLineCap = PenLineCap.Round;
        _spinner.StrokeEndLineCap = PenLineCap.Round;
        _spinner.Margin = new Thickness(Thickness / 2 + 2);
        _spinner.Opacity = 0;
        _spinner.RenderTransform = _spin;
        _spinner.RenderTransformOrigin = new Point(0.5, 0.5);

        _iconOn = MakeIcon("ZwGreen");
        _iconCut = MakeIcon("ZwRed");
        var canvas = new Canvas { Width = 60, Height = 60 };
        canvas.Children.Add(_iconOn);
        canvas.Children.Add(_iconCut);
        _icon.Child = canvas;
        _icon.Stretch = Stretch.Uniform;
        _icon.HorizontalAlignment = HorizontalAlignment.Center;
        _icon.VerticalAlignment = VerticalAlignment.Center;

        _root.RenderTransform = _scale;
        _root.RenderTransformOrigin = new Point(0.5, 0.5);
        _root.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);   // see-through, but a click anywhere in the square counts
        _root.Children.Add(track);
        _root.Children.Add(_glowOn);
        _root.Children.Add(_glowCut);
        _root.Children.Add(_ringOn);
        _root.Children.Add(_ringCut);
        _root.Children.Add(_spinner);
        _root.Children.Add(_icon);
        Content = _root;

        _root.SizeChanged += (_, _) => UpdateGeometry();
        Tapped += (_, _) => Activate();
        PointerPressed += (_, _) => Animate(_scale, "ScaleX", 0.965, 90, _scale, "ScaleY");
        PointerReleased += (_, _) => Animate(_scale, "ScaleX", 1.0, 160, _scale, "ScaleY");
        PointerExited += (_, _) => Animate(_scale, "ScaleX", 1.0, 160, _scale, "ScaleY");
        PointerCanceled += (_, _) => Animate(_scale, "ScaleX", 1.0, 160, _scale, "ScaleY");
        try { ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.Hand); } catch { }
        SetState(false, false);
    }

    /// <summary>The user clicked the button (not raised while a change is running).</summary>
    public event EventHandler? Clicked;

    private static void Ring(Ellipse e, string brushKey)
    {
        e.Stroke = Palette.Brush(brushKey);
        e.StrokeThickness = Thickness;
        e.Margin = new Thickness(Thickness / 2 + 2);
        e.Opacity = 0;
    }

    private static void Glow(Ellipse e, string brushKey)
    {
        e.Fill = new SolidColorBrush(Palette.Alpha(Palette.Col(brushKey), 0x26));
        e.Margin = new Thickness(Thickness + 16);
        e.Opacity = 0;
    }

    private static Path MakeIcon(string brushKey)
    {
        var arc = new PathFigure { StartPoint = new Point(15.86, 15.15), IsClosed = false };
        arc.Segments.Add(new ArcSegment
        {
            Point = new Point(44.14, 15.15),
            Size = new Size(22, 22),
            IsLargeArc = true,
            SweepDirection = SweepDirection.Counterclockwise,
        });
        var bar = new PathFigure { StartPoint = new Point(30, 5), IsClosed = false };
        bar.Segments.Add(new LineSegment { Point = new Point(30, 28) });
        var geometry = new PathGeometry();
        geometry.Figures.Add(arc);
        geometry.Figures.Add(bar);
        return new Path
        {
            Data = geometry,
            Stroke = Palette.Brush(brushKey),
            StrokeThickness = 5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Opacity = 0,
        };
    }

    private void UpdateGeometry()
    {
        double side = Math.Min(_root.ActualWidth, _root.ActualHeight);
        if (side < 20) return;
        _icon.Width = side * 0.34;
        _icon.Height = side * 0.34;
        double ringDiameter = side - 2 * (Thickness / 2 + 2);
        double units = Math.PI * ringDiameter / Thickness;   // the circle, measured in line widths (what StrokeDashArray uses)
        double dash = units * 0.26;
        _spinner.StrokeDashArray = new DoubleCollection { dash, units - dash };
    }

    /// <param name="local">True when Internet is cut (red), false when it is on (green).</param>
    /// <param name="switching">True while the firewall is being changed (an arc turns, clicks are ignored).</param>
    public void SetState(bool local, bool switching)
    {
        bool instant = _first;
        _first = false;
        FadeTo(_ringOn, local ? 0 : 1, instant);
        FadeTo(_glowOn, local ? 0 : 1, instant);
        FadeTo(_iconOn, local ? 0 : 1, instant);
        FadeTo(_ringCut, local ? 1 : 0, instant);
        FadeTo(_glowCut, local ? 1 : 0, instant);
        FadeTo(_iconCut, local ? 1 : 0, instant);
        if (switching != _switching || instant)
        {
            _switching = switching;
            if (switching)
            {
                StartSpin();
                FadeTo(_spinner, 1, instant);
            }
            else
            {
                FadeTo(_spinner, 0, instant, StopSpin);
            }
            FadeTo(_icon, switching ? 0.4 : 1, instant);
        }
    }

    private void Activate()
    {
        if (!_switching) Clicked?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == VirtualKey.Enter || e.Key == VirtualKey.Space)
        {
            e.Handled = true;
            Activate();
        }
    }

    private void StartSpin()
    {
        if (_spinBoard != null) return;
        var a = new DoubleAnimation
        {
            From = 0,
            To = 360,
            Duration = new Duration(TimeSpan.FromMilliseconds(1100)),
            RepeatBehavior = RepeatBehavior.Forever,
        };
        Storyboard.SetTarget(a, _spin);
        Storyboard.SetTargetProperty(a, "Angle");
        _spinBoard = new Storyboard();
        _spinBoard.Children.Add(a);
        _spinBoard.Begin();
    }

    private void StopSpin()
    {
        if (_switching) return;   // a new change started while the arc was fading out
        _spinBoard?.Stop();
        _spinBoard = null;
    }

    private void FadeTo(UIElement element, double to, bool instant, Action? done = null)
    {
        if (instant || Math.Abs(element.Opacity - to) < 0.001)
        {
            element.Opacity = to;
            done?.Invoke();
            return;
        }
        Animate(element, "Opacity", to, 420, null, null, done);
    }

    private void Animate(DependencyObject target, string property, double to, double ms, DependencyObject? target2 = null, string? property2 = null, Action? done = null)
    {
        var sb = new Storyboard();
        sb.Children.Add(Make(target, property, to, ms));
        if (target2 != null && property2 != null) sb.Children.Add(Make(target2, property2, to, ms));
        sb.Completed += (_, _) =>
        {
            _running.Remove(sb);
            done?.Invoke();
        };
        _running.Add(sb);
        sb.Begin();
    }

    private static DoubleAnimation Make(DependencyObject target, string property, double to, double ms)
    {
        var a = new DoubleAnimation
        {
            To = to,
            Duration = new Duration(TimeSpan.FromMilliseconds(ms)),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
        };
        Storyboard.SetTarget(a, target);
        Storyboard.SetTargetProperty(a, property);
        return a;
    }
}
