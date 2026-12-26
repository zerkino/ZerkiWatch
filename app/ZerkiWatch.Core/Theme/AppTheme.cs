namespace ZerkiWatch.Core.Theme;

/// <summary>The looks of the program: the dark one, the light one and four dark ones with a tint.</summary>
public enum ThemeKind
{
    Dark,
    Light,
    Blue,
    Violet,
    Green,
    Gray,
}

/// <summary>
/// The colors of the program. The choice is saved in config.txt (key Theme) with the same words as the PowerShell version:
/// auto, light, dark, blue, violet, green, gray ("auto" follows the light or dark mode that Windows gives to its programs).
/// Every theme gives a color to every name of App.xaml (the dark theme is the one written there), so a theme can never leave a part of the screen unpainted.
/// Colors are 0xAARRGGBB.
/// </summary>
public static class AppTheme
{
    /// <summary>The key of config.txt.</summary>
    public const string ConfigKey = "Theme";

    /// <summary>What an empty, missing or unknown word means (like the PowerShell version).</summary>
    public const string Default = "dark";

    /// <summary>The words that can be saved, in the order of the box of the Settings tab (the same as the PowerShell version).</summary>
    public static IReadOnlyList<string> Choices { get; } = new[] { "auto", "light", "dark", "blue", "violet", "green", "gray" };

    /// <summary>The key of the name of a choice in the language files ("set.theme_blue").</summary>
    public static string TextKey(string choice) => "set.theme_" + choice;

    /// <summary>The saved word, trimmed and in lower case; anything that is not one of the <see cref="Choices"/> is the dark theme.</summary>
    public static string Normalize(string? saved)
    {
        string word = (saved ?? "").Trim().ToLowerInvariant();
        foreach (string choice in Choices)
        {
            if (choice == word) return choice;
        }
        return Default;
    }

    /// <summary>The theme to draw: the one that was chosen, or (for "auto") the light or dark one that Windows asks the programs for.</summary>
    public static ThemeKind Resolve(string? saved, bool windowsUsesLight) => Normalize(saved) switch
    {
        "auto" => windowsUsesLight ? ThemeKind.Light : ThemeKind.Dark,
        "light" => ThemeKind.Light,
        "blue" => ThemeKind.Blue,
        "violet" => ThemeKind.Violet,
        "green" => ThemeKind.Green,
        "gray" => ThemeKind.Gray,
        _ => ThemeKind.Dark,
    };

    /// <summary>True for the theme whose standard controls (switches, boxes, menus, dialogs) must be drawn in the light style of Windows.</summary>
    public static bool IsLight(ThemeKind kind) => kind == ThemeKind.Light;

    /// <summary>
    /// Windows says that programs should be light (HKCU ... Themes\Personalize, AppsUseLightTheme = 1). Dark when the value is missing or unreadable.
    /// </summary>
    public static bool WindowsUsesLightTheme()
    {
        try
        {
            object? value = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", null);
            return value is int n && n == 1;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>The names of every color (the same for every theme), in the order of App.xaml.</summary>
    public static IReadOnlyList<string> Keys => DarkColors.Select(c => c.Key).ToArray();

    /// <summary>Every color of a theme, by name.</summary>
    public static IReadOnlyDictionary<string, uint> Colors(ThemeKind kind) => Palettes[kind];

    // ---- the dark theme: the colors of App.xaml (checked against that file by a test) ----

    private static readonly (string Key, uint Color)[] DarkColors =
    {
        ("ZwBg", 0xFF111216u), ("ZwCard", 0xFF191B21u), ("ZwBorder", 0xFF2C2F38u), ("ZwTrack", 0xFF252831u),
        ("ZwText", 0xFFEEF0F4u), ("ZwMuted", 0xFF8C929Eu),
        ("ZwGreen", 0xFF4ADE80u), ("ZwRed", 0xFFFF6358u), ("ZwAmber", 0xFFFBBF24u),
        ("ZwDl", 0xFF38BDF8u), ("ZwUl", 0xFFF4C45Au), ("ZwCpu", 0xFF4ADE80u), ("ZwRam", 0xFF2DD4BFu), ("ZwGpu", 0xFFF472B6u), ("ZwDsk", 0xFF94A3B8u),
        ("ZwBarTop", 0xFF1E2027u), ("ZwBarBottom", 0xFF111216u), ("ZwBarBorder", 0xFF343842u),
        ("ZwOverlay", 0xFFFFFFFFu), ("ZwBarLine", 0x26FFFFFFu), ("ZwHover", 0x14FFFFFFu), ("ZwCell", 0x0DFFFFFFu), ("ZwCellHover", 0x1AFFFFFFu),
        ("ButtonBackground", 0xFF20232Bu), ("ButtonBackgroundPointerOver", 0xFF2A2E38u), ("ButtonBackgroundPressed", 0xFF333845u), ("ButtonBackgroundDisabled", 0xFF171A1Fu),
        ("ButtonForeground", 0xFFEEF0F4u), ("ButtonForegroundPointerOver", 0xFFFFFFFFu), ("ButtonForegroundPressed", 0xFFC9CED8u), ("ButtonForegroundDisabled", 0xFF5C6472u),
        ("ButtonBorderBrush", 0xFF2C2F38u), ("ButtonBorderBrushPointerOver", 0xFF3A3F4Bu), ("ButtonBorderBrushPressed", 0xFF3A3F4Bu), ("ButtonBorderBrushDisabled", 0xFF20232Au),
    };

    // ---- the light theme: warm light gray behind white cards; the colors of the figures are darker than on the dark theme so that they stay readable on white ----

    private static readonly (string Key, uint Color)[] LightColors =
    {
        ("ZwBg", 0xFFE5E3DDu), ("ZwCard", 0xFFFFFFFFu), ("ZwBorder", 0xFFD2CEC6u), ("ZwTrack", 0xFFE9E6E0u),
        ("ZwText", 0xFF18181Bu), ("ZwMuted", 0xFF585A64u),
        ("ZwGreen", 0xFF15803Du), ("ZwRed", 0xFFDC2626u), ("ZwAmber", 0xFFB45309u),
        ("ZwDl", 0xFF0284C7u), ("ZwUl", 0xFFA16207u), ("ZwCpu", 0xFF15803Du), ("ZwRam", 0xFF0F766Eu), ("ZwGpu", 0xFFDB2777u), ("ZwDsk", 0xFF475569u),
        ("ZwBarTop", 0xFFF4F2EEu), ("ZwBarBottom", 0xFFE5E3DDu), ("ZwBarBorder", 0xFFB8B4ACu),
        ("ZwOverlay", 0xFF000000u), ("ZwBarLine", 0x26000000u), ("ZwHover", 0x14000000u), ("ZwCell", 0x0D000000u), ("ZwCellHover", 0x1A000000u),
        ("ButtonBackground", 0xFFF0EEE9u), ("ButtonBackgroundPointerOver", 0xFFE6E3DCu), ("ButtonBackgroundPressed", 0xFFDBD7CFu), ("ButtonBackgroundDisabled", 0xFFF6F4F0u),
        ("ButtonForeground", 0xFF18181Bu), ("ButtonForegroundPointerOver", 0xFF000000u), ("ButtonForegroundPressed", 0xFF3C3E46u), ("ButtonForegroundDisabled", 0xFF9C9EA6u),
        ("ButtonBorderBrush", 0xFFD2CEC6u), ("ButtonBorderBrushPointerOver", 0xFFBEBAB2u), ("ButtonBorderBrushPressed", 0xFFBEBAB2u), ("ButtonBorderBrushDisabled", 0xFFE6E3DDu),
    };

    /// <summary>The eight colors that a tinted dark theme changes (the ones of the PowerShell version); the grays that sit on them follow.</summary>
    private readonly record struct Tint(uint Bg, uint Card, uint Border, uint Muted, uint BarTop, uint BarBorder, uint Text, uint Accent);

    private static readonly Dictionary<ThemeKind, IReadOnlyDictionary<string, uint>> Palettes = Build();

    private static Dictionary<ThemeKind, IReadOnlyDictionary<string, uint>> Build()
    {
        var dark = DarkColors.ToDictionary(c => c.Key, c => c.Color);
        return new Dictionary<ThemeKind, IReadOnlyDictionary<string, uint>>
        {
            [ThemeKind.Dark] = dark,
            [ThemeKind.Light] = LightColors.ToDictionary(c => c.Key, c => c.Color),
            [ThemeKind.Blue] = Tinted(dark, new Tint(Rgb(11, 17, 28), Rgb(17, 26, 43), Rgb(33, 48, 76), Rgb(128, 146, 176), Rgb(22, 34, 58), Rgb(44, 62, 98), Rgb(235, 242, 255), Rgb(56, 189, 248))),
            [ThemeKind.Violet] = Tinted(dark, new Tint(Rgb(16, 13, 26), Rgb(25, 20, 41), Rgb(48, 39, 78), Rgb(150, 138, 180), Rgb(33, 26, 56), Rgb(62, 50, 100), Rgb(243, 238, 255), Rgb(167, 139, 250))),
            [ThemeKind.Green] = Tinted(dark, new Tint(Rgb(10, 19, 16), Rgb(16, 29, 24), Rgb(31, 54, 45), Rgb(125, 160, 145), Rgb(20, 38, 31), Rgb(40, 70, 58), Rgb(236, 250, 243), Rgb(74, 222, 128))),
            [ThemeKind.Gray] = Tinted(dark, new Tint(Rgb(24, 24, 24), Rgb(33, 33, 33), Rgb(58, 58, 58), Rgb(150, 150, 150), Rgb(40, 40, 40), Rgb(70, 70, 70), Rgb(240, 240, 240), Rgb(200, 200, 200))),
        };
    }

    /// <summary>
    /// A dark theme with a tint: the eight colors of the tint, and the other grays of the dark theme moved by as much as the card or the lines moved
    /// (the track of the gauges, the buttons and their frames), so that everything keeps the same contrast with its background.
    /// </summary>
    private static Dictionary<string, uint> Tinted(Dictionary<string, uint> dark, Tint t)
    {
        var map = new Dictionary<string, uint>(dark)
        {
            ["ZwBg"] = t.Bg,
            ["ZwBarBottom"] = t.Bg,
            ["ZwCard"] = t.Card,
            ["ZwBorder"] = t.Border,
            ["ZwMuted"] = t.Muted,
            ["ZwBarTop"] = t.BarTop,
            ["ZwBarBorder"] = t.BarBorder,
            ["ZwText"] = t.Text,
            ["ZwGreen"] = t.Accent,
            ["ZwCpu"] = t.Accent,
            ["ButtonForeground"] = t.Text,
            ["ButtonBorderBrush"] = t.Border,
            ["ButtonForegroundPressed"] = Mix(t.Text, t.Bg, 0.17),
            ["ButtonForegroundDisabled"] = Mix(t.Muted, t.Bg, 0.4),
        };
        foreach (string key in new[] { "ZwTrack", "ButtonBackground", "ButtonBackgroundPointerOver", "ButtonBackgroundPressed", "ButtonBackgroundDisabled" })
            map[key] = Shift(dark[key], dark["ZwCard"], t.Card);
        foreach (string key in new[] { "ButtonBorderBrushPointerOver", "ButtonBorderBrushPressed", "ButtonBorderBrushDisabled" })
            map[key] = Shift(dark[key], dark["ZwBorder"], t.Border);
        return map;
    }

    private static uint Rgb(int r, int g, int b) => 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b;

    private static int Channel(uint color, int shift) => (int)((color >> shift) & 0xFF);

    private static int Clamp(int v) => Math.Max(0, Math.Min(255, v));

    /// <summary>The color <paramref name="c"/> moved by the same amount as <paramref name="reference"/> moved to <paramref name="to"/> (channel by channel).</summary>
    private static uint Shift(uint c, uint reference, uint to) => Rgb(
        Clamp(Channel(c, 16) + Channel(to, 16) - Channel(reference, 16)),
        Clamp(Channel(c, 8) + Channel(to, 8) - Channel(reference, 8)),
        Clamp(Channel(c, 0) + Channel(to, 0) - Channel(reference, 0)));

    /// <summary>A part (0 to 1) of the way from <paramref name="a"/> to <paramref name="b"/>.</summary>
    private static uint Mix(uint a, uint b, double part) => Rgb(
        Clamp((int)Math.Round(Channel(a, 16) + (Channel(b, 16) - Channel(a, 16)) * part)),
        Clamp((int)Math.Round(Channel(a, 8) + (Channel(b, 8) - Channel(a, 8)) * part)),
        Clamp((int)Math.Round(Channel(a, 0) + (Channel(b, 0) - Channel(a, 0)) * part)));
}
