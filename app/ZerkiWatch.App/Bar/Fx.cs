using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.UI;
using ZerkiWatch.Core.Diagnostics;

namespace ZerkiWatch.Bar;

/// <summary>
/// Small animations for the bar. They never throw: when one cannot run, the final value is simply set.
/// The final value is always written first and the animation only plays the way there (it does not hold its end value),
/// so a later direct change is never hidden by an old animation.
/// </summary>
internal static class Fx
{
    private static readonly HashSet<Storyboard> Running = new();

    /// <summary>Moves a number (the length of a meter, an opacity) smoothly from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static void Move(DependencyObject target, string property, double from, double to, double ms, Action<double> setFinal)
    {
        setFinal(to);
        if (ms <= 0 || Math.Abs(from - to) < 0.002) return;
        try
        {
            var animation = new DoubleAnimation
            {
                From = from,
                To = to,
                Duration = new Duration(TimeSpan.FromMilliseconds(ms)),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop,
            };
            Storyboard.SetTarget(animation, target);
            Storyboard.SetTargetProperty(animation, property);
            Run(animation);
        }
        catch (Exception ex)
        {
            AppLog.Error("animation", ex);
        }
    }

    /// <summary>Changes the color of a brush that belongs to one element only (never a brush shared through the palette).</summary>
    public static void Tint(SolidColorBrush brush, Color to, double ms)
    {
        Color from = brush.Color;
        brush.Color = to;
        if (ms <= 0 || from == to) return;
        try
        {
            var animation = new ColorAnimation
            {
                From = from,
                To = to,
                Duration = new Duration(TimeSpan.FromMilliseconds(ms)),
                FillBehavior = FillBehavior.Stop,
            };
            Storyboard.SetTarget(animation, brush);
            Storyboard.SetTargetProperty(animation, "Color");
            Run(animation);
        }
        catch (Exception ex)
        {
            AppLog.Error("animation", ex);
        }
    }

    private static void Run(Timeline animation)
    {
        var board = new Storyboard();
        board.Children.Add(animation);
        board.Completed += (_, _) => Running.Remove(board);
        Running.Add(board);
        board.Begin();
    }
}
