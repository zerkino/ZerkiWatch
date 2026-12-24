using System.Globalization;
using ZerkiWatch.Core.Config;

namespace ZerkiWatch.Core.Bar;

/// <summary>The indicators of the floating bar, in the fixed order in which they are shown.</summary>
public enum BarItem
{
    Mode,
    Dl,
    Ul,
    Cpu,
    Ram,
    Gpu,
    Dsk,
}

/// <summary>
/// What is kept about the floating bar and the desktop widget in config.txt.
/// Same keys as the PowerShell version (X, Y, Scale, Top, Bar, Items, Widget, WX, WY) plus BarCompact (the slim style),
/// WScale and WTop (the widget now has its own size and its own "stays on top", the bar keeps Scale and Top);
/// the other keys of the file are left alone.
/// </summary>
public sealed class BarSettings
{
    public const double MinScale = 0.5;
    public const double MaxScale = 2.0;

    /// <summary>All the indicators, in the order in which they are shown.</summary>
    public static readonly IReadOnlyList<BarItem> AllItems = new[] { BarItem.Mode, BarItem.Dl, BarItem.Ul, BarItem.Cpu, BarItem.Ram, BarItem.Gpu, BarItem.Dsk };

    /// <summary>The small bar: the mode and the two speeds.</summary>
    public static readonly IReadOnlyList<BarItem> MiniItems = new[] { BarItem.Mode, BarItem.Dl, BarItem.Ul };

    /// <summary>The indicators that are shown (never empty, always in the fixed order).</summary>
    public IReadOnlyList<BarItem> Items { get; private set; } = AllItems;

    /// <summary>Size factor of the bar and of the widget (0.5 to 2).</summary>
    public double Scale { get; set; } = 1.0;

    /// <summary>Stays above the other windows.</summary>
    public bool Top { get; set; } = true;

    public bool BarVisible { get; set; } = true;

    /// <summary>The slim style: one line, no curves and no gauges under the numbers.</summary>
    public bool Compact { get; set; }

    /// <summary>
    /// Built into the taskbar (key <c>Dock</c>, the same as the PowerShell version): next to the clock, as high as the taskbar, size and place chosen by it.
    /// The size and the place of <see cref="Scale"/>, <see cref="X"/> and <see cref="Y"/> are kept for when the bar is free again.
    /// </summary>
    public bool Dock { get; set; }

    public bool WidgetVisible { get; set; }

    /// <summary>Size factor of the desktop widget (0.5 to 2), apart from the one of the bar.</summary>
    public double WidgetScale { get; set; } = 1.0;

    /// <summary>The widget stays above the other windows.</summary>
    public bool WidgetTop { get; set; } = true;

    /// <summary>Place of the bar on the screen in pixels (null = not chosen yet).</summary>
    public int? X { get; set; }

    public int? Y { get; set; }

    public int? WidgetX { get; set; }

    public int? WidgetY { get; set; }

    public bool Has(BarItem item) => Items.Contains(item);

    /// <summary>Chooses the indicators. Duplicates are dropped and the order is the fixed one. Returns false (nothing changes) when the list is empty.</summary>
    public bool SetItems(IEnumerable<BarItem> items)
    {
        List<BarItem> list = Normalize(items);
        if (list.Count == 0) return false;
        Items = list;
        return true;
    }

    public static List<BarItem> Normalize(IEnumerable<BarItem> items)
    {
        var wanted = new HashSet<BarItem>(items);
        return AllItems.Where(wanted.Contains).ToList();
    }

    /// <summary>The key of an indicator in config.txt: mode, dl, ul, cpu, ram, gpu, dsk.</summary>
    public static string KeyOf(BarItem item) => item.ToString().ToLowerInvariant();

    /// <summary>"mode, dl,UL,xyz" gives Mode, Dl, Ul (unknown names are dropped).</summary>
    public static List<BarItem> ParseItems(string text)
    {
        var found = new List<BarItem>();
        foreach (string part in (text ?? "").Split(','))
        {
            string key = part.Trim().ToLowerInvariant();
            foreach (BarItem item in AllItems)
            {
                if (KeyOf(item) == key) found.Add(item);
            }
        }
        return Normalize(found);
    }

    public static double ClampScale(double value) => Math.Max(MinScale, Math.Min(MaxScale, value));

    public static BarSettings Load(ConfigFile config)
    {
        var s = new BarSettings();
        string scale = config.Get("Scale");
        if (scale.Length > 0
            && double.TryParse(scale, NumberStyles.Float, CultureInfo.InvariantCulture, out double sv)
            && sv >= MinScale && sv <= MaxScale)
        {
            s.Scale = sv;
        }
        string widgetScale = config.Get("WScale");
        if (widgetScale.Length > 0
            && double.TryParse(widgetScale, NumberStyles.Float, CultureInfo.InvariantCulture, out double wsv)
            && wsv >= MinScale && wsv <= MaxScale)
        {
            s.WidgetScale = wsv;
        }
        s.WidgetTop = config.GetBool("WTop", true);
        s.Top = config.GetBool("Top", true);
        s.BarVisible = config.Get("Bar") != "0";
        s.Compact = config.GetBool("BarCompact", false);
        s.Dock = config.GetBool("Dock", false);
        s.WidgetVisible = config.GetBool("Widget", false);
        List<BarItem> items = ParseItems(config.Get("Items"));
        if (items.Count > 0) s.Items = items;
        if (TryInt(config, "X", out int x) && TryInt(config, "Y", out int y))
        {
            s.X = x;
            s.Y = y;
        }
        if (TryInt(config, "WX", out int wx) && TryInt(config, "WY", out int wy))
        {
            s.WidgetX = wx;
            s.WidgetY = wy;
        }
        return s;
    }

    public void Save(ConfigFile config)
    {
        CultureInfo inv = CultureInfo.InvariantCulture;
        if (X is int x && Y is int y)
        {
            config.Set("X", x.ToString(inv));
            config.Set("Y", y.ToString(inv));
        }
        else
        {
            config.Remove("X");
            config.Remove("Y");
        }
        config.Set("Scale", Scale.ToString("0.##", inv));
        config.SetBool("Top", Top);
        config.SetBool("Bar", BarVisible);
        config.Set("Items", string.Join(",", Items.Select(KeyOf)));
        config.SetBool("BarCompact", Compact);
        config.SetBool("Dock", Dock);
        config.SetBool("Widget", WidgetVisible);
        config.Set("WScale", WidgetScale.ToString("0.##", inv));
        config.SetBool("WTop", WidgetTop);
        if (WidgetX is int wx && WidgetY is int wy)
        {
            config.Set("WX", wx.ToString(inv));
            config.Set("WY", wy.ToString(inv));
        }
        else
        {
            config.Remove("WX");
            config.Remove("WY");
        }
    }

    private static bool TryInt(ConfigFile config, string key, out int value)
    {
        value = 0;
        return config.Has(key) && int.TryParse(config.Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }
}
