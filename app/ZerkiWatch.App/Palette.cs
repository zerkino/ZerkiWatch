using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using ZerkiWatch.Core.Diagnostics;
using ZerkiWatch.Core.Modes;
using ZerkiWatch.Core.Theme;

namespace ZerkiWatch;

/// <summary>
/// The colors of App.xaml (one place), for the code that builds shapes or needs a see-through variant.
/// The theme is applied once, at the start (<see cref="Apply"/>): the brushes of App.xaml are given the colors of the chosen theme before any window exists,
/// so every screen, shape and gradient that is built afterwards has them. A change of theme restarts the program.
/// </summary>
internal static class Palette
{
    /// <summary>The theme that is drawn.</summary>
    public static ThemeKind Kind { get; private set; } = ThemeKind.Dark;

    /// <summary>True for the light theme: its standard controls, menus and dialogs must be drawn in the light style of Windows.</summary>
    public static bool IsLight => AppTheme.IsLight(Kind);

    /// <summary>Gives the brushes of <paramref name="resources"/> (App.xaml) the colors of a theme. The brushes stay the same objects: whatever is bound to them follows.</summary>
    public static void Apply(ThemeKind kind, ResourceDictionary resources)
    {
        foreach (KeyValuePair<string, uint> pair in AppTheme.Colors(kind))
        {
            try { ((SolidColorBrush)resources[pair.Key]).Color = FromArgb(pair.Value); }
            catch (Exception ex) { AppLog.Error("theme color " + pair.Key, ex); }
        }
        Kind = kind;
    }

    public static Color FromArgb(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    public static SolidColorBrush Brush(string key) => (SolidColorBrush)Application.Current.Resources[key];

    public static Color Col(string key) => Brush(key).Color;

    public static Color Alpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    /// <summary>The color of the thin lines and veils laid over a surface (white on a dark theme, black on the light one), with this opacity (0 to 255).</summary>
    public static Color Overlay(byte alpha) => Alpha(Col("ZwOverlay"), alpha);

    public static SolidColorBrush ToneBrush(Tone tone) => Brush(tone switch
    {
        Tone.Good => "ZwGreen",
        Tone.Warn => "ZwAmber",
        Tone.Bad => "ZwRed",
        _ => "ZwMuted",
    });

    /// <summary>Green below 60 %, amber from 60 %, red from 85 % (same thresholds as the PowerShell version).</summary>
    public static SolidColorBrush LoadBrush(double percent) => Brush(percent >= 85 ? "ZwRed" : percent >= 60 ? "ZwAmber" : "ZwGreen");
}
