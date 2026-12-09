using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using ZerkiWatch.Core.Modes;

namespace ZerkiWatch;

/// <summary>The colors of App.xaml (one place), for the code that builds shapes or needs a see-through variant.</summary>
internal static class Palette
{
    public static SolidColorBrush Brush(string key) => (SolidColorBrush)Application.Current.Resources[key];

    public static Color Col(string key) => Brush(key).Color;

    public static Color Alpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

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
