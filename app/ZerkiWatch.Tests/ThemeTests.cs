using System.Text.RegularExpressions;
using Xunit;
using ZerkiWatch.Core;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Theme;

namespace ZerkiWatch.Tests;

public class ThemeTests
{
    private static readonly ThemeKind[] All = Enum.GetValues<ThemeKind>();

    private static readonly string[] SeeThrough = { "ZwBarLine", "ZwHover", "ZwCell", "ZwCellHover" };

    // ---- the choice ----

    [Fact]
    public void TheChoicesAreTheSevenWordsOfThePowerShellVersionInTheOrderOfItsBox()
    {
        Assert.Equal(new[] { "auto", "light", "dark", "blue", "violet", "green", "gray" }, AppTheme.Choices);
        Assert.Equal("Theme", AppTheme.ConfigKey);
        Assert.Equal("dark", AppTheme.Default);
    }

    [Theory]
    [InlineData("auto", "auto")]
    [InlineData("light", "light")]
    [InlineData("dark", "dark")]
    [InlineData("blue", "blue")]
    [InlineData("violet", "violet")]
    [InlineData("green", "green")]
    [InlineData("gray", "gray")]
    [InlineData("  Light ", "light")]
    [InlineData("BLUE", "blue")]
    [InlineData("", "dark")]
    [InlineData(null, "dark")]
    [InlineData("pink", "dark")]
    [InlineData("grey", "dark")]
    [InlineData("1", "dark")]
    public void AWordThatIsNotOneOfTheSevenIsTheDarkTheme(string? saved, string expected)
    {
        Assert.Equal(expected, AppTheme.Normalize(saved));
    }

    [Theory]
    [InlineData("light", false, ThemeKind.Light)]
    [InlineData("light", true, ThemeKind.Light)]
    [InlineData("dark", true, ThemeKind.Dark)]
    [InlineData("dark", false, ThemeKind.Dark)]
    [InlineData("blue", true, ThemeKind.Blue)]
    [InlineData("violet", true, ThemeKind.Violet)]
    [InlineData("green", false, ThemeKind.Green)]
    [InlineData("gray", true, ThemeKind.Gray)]
    [InlineData("auto", true, ThemeKind.Light)]
    [InlineData("auto", false, ThemeKind.Dark)]
    [InlineData(null, true, ThemeKind.Dark)]
    [InlineData("nonsense", true, ThemeKind.Dark)]
    public void OnlyAutoFollowsWindows(string? saved, bool windowsUsesLight, ThemeKind expected)
    {
        Assert.Equal(expected, AppTheme.Resolve(saved, windowsUsesLight));
    }

    [Fact]
    public void EveryChoiceHasANameInEveryLanguage()
    {
        LangDb db = LangDb.LoadEmbedded();
        foreach (string code in new[] { "fr", "en", "de", "es", "it", "pt" })
        {
            foreach (string key in new[] { "set.theme", "set.theme_hint", "bal.theme_restart" }.Concat(AppTheme.Choices.Select(AppTheme.TextKey)))
                Assert.True(!string.IsNullOrWhiteSpace(db.Raw(code, key)), code + ": " + key);
        }
    }

    [Fact]
    public void TheNamesOfTheChoicesAreDifferentInEveryLanguage()
    {
        LangDb db = LangDb.LoadEmbedded();
        foreach (string code in new[] { "fr", "en", "de", "es", "it", "pt" })
        {
            string[] names = AppTheme.Choices.Select(c => db.Raw(code, AppTheme.TextKey(c)) ?? "").ToArray();
            Assert.Equal(names.Length, names.Distinct().Count());
        }
    }

    [Fact]
    public void ReadingTheLightModeOfWindowsNeverFails()
    {
        _ = AppTheme.WindowsUsesLightTheme();
    }

    [Fact]
    public void TheCommandLineCanChooseTheThemeAndNameTheProgramToWaitFor()
    {
        StartupOptions none = StartupOptions.Parse(Array.Empty<string>());
        Assert.Null(none.Theme);
        Assert.Equal(0, none.After);

        StartupOptions o = StartupOptions.Parse(new[] { "--theme", "Light", "--after", "4321" });
        Assert.Equal("light", o.Theme);
        Assert.Equal(4321, o.After);

        StartupOptions eq = StartupOptions.Parse(new[] { "--theme=blue", "--after=17" });
        Assert.Equal("blue", eq.Theme);
        Assert.Equal(17, eq.After);

        Assert.Equal("gray", StartupOptions.Parse(new[] { "--theme", "violet", "--theme", "gray" }).Theme);   // the last one wins
        Assert.Equal(0, StartupOptions.Parse(new[] { "--after", "abc" }).After);
        Assert.Equal(0, StartupOptions.Parse(new[] { "--after", "-5" }).After);
        Assert.Null(StartupOptions.Parse(new[] { "--theme" }).Theme);
    }

    // ---- the colors ----

    [Fact]
    public void EveryThemeHasEveryColorOfTheSameNames()
    {
        IReadOnlyList<string> keys = AppTheme.Keys;
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.True(keys.Count >= 30);
        foreach (ThemeKind kind in All)
        {
            IReadOnlyDictionary<string, uint> colors = AppTheme.Colors(kind);
            Assert.Equal(keys.OrderBy(k => k, StringComparer.Ordinal), colors.Keys.OrderBy(k => k, StringComparer.Ordinal));
        }
    }

    [Fact]
    public void OnlyTheLinesAndVeilsAreSeeThroughAndTheyAreWhiteOnDarkThemesAndBlackOnTheLightOne()
    {
        foreach (ThemeKind kind in All)
        {
            IReadOnlyDictionary<string, uint> c = AppTheme.Colors(kind);
            uint overlay = c["ZwOverlay"];
            Assert.Equal(0xFFu, overlay >> 24);
            Assert.Equal(kind == ThemeKind.Light ? 0x000000u : 0xFFFFFFu, overlay & 0xFFFFFF);
            foreach (KeyValuePair<string, uint> pair in c)
            {
                uint alpha = pair.Value >> 24;
                if (SeeThrough.Contains(pair.Key))
                {
                    Assert.True(alpha > 0 && alpha < 0x80, kind + " " + pair.Key + " should be a faint veil");
                    Assert.Equal(overlay & 0xFFFFFF, pair.Value & 0xFFFFFF);
                }
                else
                {
                    Assert.True(alpha == 0xFF, kind + " " + pair.Key + " should be opaque");
                }
            }
        }
    }

    [Fact]
    public void OnlyTheLightThemeIsLight()
    {
        foreach (ThemeKind kind in All)
        {
            IReadOnlyDictionary<string, uint> c = AppTheme.Colors(kind);
            Assert.Equal(kind == ThemeKind.Light, AppTheme.IsLight(kind));
            Assert.Equal(kind == ThemeKind.Light, Luminance(c["ZwBg"]) > 0.5);
            Assert.Equal(kind == ThemeKind.Light, Luminance(c["ZwCard"]) > 0.5);
            Assert.Equal(kind != ThemeKind.Light, Luminance(c["ZwText"]) > 0.5);
        }
    }

    [Theory]
    [InlineData(ThemeKind.Blue, "0B111C", "111A2B", "21304C", "8092B0", "16223A", "2C3E62", "EBF2FF", "38BDF8")]
    [InlineData(ThemeKind.Violet, "100D1A", "191429", "30274E", "968AB4", "211A38", "3E3264", "F3EEFF", "A78BFA")]
    [InlineData(ThemeKind.Green, "0A1310", "101D18", "1F362D", "7DA091", "14261F", "28463A", "ECFAF3", "4ADE80")]
    [InlineData(ThemeKind.Gray, "181818", "212121", "3A3A3A", "969696", "282828", "464646", "F0F0F0", "C8C8C8")]
    public void TheFourTintsHaveTheEightColorsOfThePowerShellVersion(ThemeKind kind, string bg, string card, string border, string muted, string barTop, string barBorder, string text, string accent)
    {
        IReadOnlyDictionary<string, uint> c = AppTheme.Colors(kind);
        Assert.Equal(Hex(bg), c["ZwBg"] & 0xFFFFFF);
        Assert.Equal(Hex(bg), c["ZwBarBottom"] & 0xFFFFFF);
        Assert.Equal(Hex(card), c["ZwCard"] & 0xFFFFFF);
        Assert.Equal(Hex(border), c["ZwBorder"] & 0xFFFFFF);
        Assert.Equal(Hex(muted), c["ZwMuted"] & 0xFFFFFF);
        Assert.Equal(Hex(barTop), c["ZwBarTop"] & 0xFFFFFF);
        Assert.Equal(Hex(barBorder), c["ZwBarBorder"] & 0xFFFFFF);
        Assert.Equal(Hex(text), c["ZwText"] & 0xFFFFFF);
        Assert.Equal(Hex(accent), c["ZwGreen"] & 0xFFFFFF);
        Assert.Equal(Hex(accent), c["ZwCpu"] & 0xFFFFFF);
    }

    [Fact]
    public void TheTintsKeepTheColorsOfTheFiguresThatTheOldOnesDidNotChange()
    {
        IReadOnlyDictionary<string, uint> dark = AppTheme.Colors(ThemeKind.Dark);
        foreach (ThemeKind kind in new[] { ThemeKind.Blue, ThemeKind.Violet, ThemeKind.Green, ThemeKind.Gray })
        {
            IReadOnlyDictionary<string, uint> c = AppTheme.Colors(kind);
            foreach (string key in new[] { "ZwRed", "ZwAmber", "ZwDl", "ZwUl", "ZwRam", "ZwGpu", "ZwDsk", "ZwOverlay", "ZwBarLine", "ZwHover", "ZwCell", "ZwCellHover", "ButtonForegroundPointerOver" })
                Assert.Equal(dark[key], c[key]);
        }
    }

    [Fact]
    public void TextIsReadableOnEveryBackgroundOfEveryTheme()
    {
        foreach (ThemeKind kind in All)
        {
            IReadOnlyDictionary<string, uint> c = AppTheme.Colors(kind);
            string t = kind.ToString();
            foreach (string back in new[] { "ZwBg", "ZwCard", "ZwBarTop", "ZwBarBottom" })
                AtLeast(7.0, c["ZwText"], c[back], t + ": text on " + back);
            foreach (string back in new[] { "ZwBg", "ZwCard", "ZwBarTop" })
                AtLeast(4.5, c["ZwMuted"], c[back], t + ": muted text on " + back);
            AtLeast(7.0, c["ButtonForeground"], c["ButtonBackground"], t + ": button");
            AtLeast(7.0, c["ButtonForegroundPointerOver"], c["ButtonBackgroundPointerOver"], t + ": button under the mouse");
            AtLeast(4.5, c["ButtonForegroundPressed"], c["ButtonBackgroundPressed"], t + ": button pressed");
            AtLeast(2.0, c["ButtonForegroundDisabled"], c["ButtonBackgroundDisabled"], t + ": button disabled");
        }
    }

    [Fact]
    public void TheFiguresAndCurvesStandOutOnTheCardOfEveryTheme()
    {
        foreach (ThemeKind kind in All)
        {
            IReadOnlyDictionary<string, uint> c = AppTheme.Colors(kind);
            foreach (string figure in new[] { "ZwGreen", "ZwRed", "ZwAmber", "ZwDl", "ZwUl", "ZwCpu", "ZwRam", "ZwGpu", "ZwDsk" })
                AtLeast(3.0, c[figure], c["ZwCard"], kind + ": " + figure + " on the card");
            foreach (string status in new[] { "ZwGreen", "ZwRed", "ZwAmber" })
                AtLeast(3.0, c[status], c["ZwBg"], kind + ": " + status + " on the background");
        }
    }

    [Fact]
    public void FramesAndTracksCanBeSeenOnTheirSurface()
    {
        foreach (ThemeKind kind in All)
        {
            IReadOnlyDictionary<string, uint> c = AppTheme.Colors(kind);
            AtLeast(1.1, c["ZwBorder"], c["ZwCard"], kind + ": frame of a card");
            AtLeast(1.1, c["ZwTrack"], c["ZwCard"], kind + ": track of a gauge");
            AtLeast(1.2, c["ZwBarBorder"], c["ZwBarBottom"], kind + ": frame of the bar");
            AtLeast(1.05, c["ZwCard"], c["ZwBg"], kind + ": card on the background");
        }
    }

    [Fact]
    public void AllSixThemesAreDifferent()
    {
        var seen = new HashSet<string>();
        foreach (ThemeKind kind in All)
        {
            IReadOnlyDictionary<string, uint> c = AppTheme.Colors(kind);
            Assert.True(seen.Add(string.Join(",", AppTheme.Keys.Select(k => c[k]))), kind + " is the same as another theme");
        }
        Assert.NotEqual(AppTheme.Colors(ThemeKind.Dark)["ZwBg"], AppTheme.Colors(ThemeKind.Blue)["ZwBg"]);
    }

    // ---- App.xaml ----

    [Fact]
    public void AppXamlHoldsTheDarkThemeAndTheSameNamesAsEveryTheme()
    {
        string xaml = File.ReadAllText(FindAppXaml());
        MatchCollection brushes = Regex.Matches(xaml, @"<SolidColorBrush\s+x:Key=""(?<key>\w+)""\s+Color=""#(?<hex>[0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})""\s*/>");
        Assert.True(brushes.Count >= 30);
        var inXaml = new Dictionary<string, uint>();
        foreach (Match m in brushes)
        {
            string hex = m.Groups["hex"].Value;
            uint value = Convert.ToUInt32(hex, 16);
            if (hex.Length == 6) value |= 0xFF000000u;
            inXaml[m.Groups["key"].Value] = value;
        }
        Assert.Equal(AppTheme.Keys.OrderBy(k => k, StringComparer.Ordinal), inXaml.Keys.OrderBy(k => k, StringComparer.Ordinal));
        IReadOnlyDictionary<string, uint> dark = AppTheme.Colors(ThemeKind.Dark);
        foreach (KeyValuePair<string, uint> pair in inXaml)
            Assert.True(dark[pair.Key] == pair.Value, "App.xaml " + pair.Key + " is " + pair.Value.ToString("X8") + " but the dark theme says " + dark[pair.Key].ToString("X8"));
    }

    // ---- helpers ----

    private static string FindAppXaml()
    {
        string? dir = AppContext.BaseDirectory;
        for (int i = 0; i < 10 && dir != null; i++)
        {
            string candidate = Path.Combine(dir, "ZerkiWatch.App", "App.xaml");
            if (File.Exists(candidate)) return candidate;
            dir = Path.GetDirectoryName(dir);
        }
        throw new FileNotFoundException("App.xaml was not found above " + AppContext.BaseDirectory);
    }

    private static uint Hex(string rgb) => Convert.ToUInt32(rgb, 16);

    private static double Linear(int channel)
    {
        double c = channel / 255.0;
        return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    /// <summary>Relative luminance of WCAG (0 = black, 1 = white).</summary>
    private static double Luminance(uint color) =>
        0.2126 * Linear((int)((color >> 16) & 0xFF)) + 0.7152 * Linear((int)((color >> 8) & 0xFF)) + 0.0722 * Linear((int)(color & 0xFF));

    private static double Contrast(uint a, uint b)
    {
        double la = Luminance(a), lb = Luminance(b);
        if (la < lb) (la, lb) = (lb, la);
        return (la + 0.05) / (lb + 0.05);
    }

    private static void AtLeast(double wanted, uint front, uint back, string what)
    {
        double ratio = Contrast(front, back);
        Assert.True(ratio >= wanted, what + ": contrast " + ratio.ToString("0.00") + " is under " + wanted.ToString("0.00"));
    }
}
