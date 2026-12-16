using System.Globalization;

namespace ZerkiWatch.Core.Bar;

/// <summary>Numbers as the bar and the widget show them.</summary>
public static class BarFormat
{
    /// <summary>
    /// A speed with its unit: the unit follows the size ("12.3" "Mbps", "850" "kbps", "1.25" "Gbps"),
    /// so that a few kilobits do not show as 0.0 and the numbers stay short.
    /// </summary>
    public static (string Value, string Unit) Rate(double mbps, IFormatProvider? provider = null)
    {
        provider ??= CultureInfo.CurrentCulture;
        if (double.IsNaN(mbps) || double.IsInfinity(mbps) || mbps < 0) mbps = 0;
        if (mbps >= 999.5)
        {
            double g = mbps / 1000.0;
            return (g.ToString(g >= 9.995 ? "0.0" : "0.00", provider), "Gbps");
        }
        if (mbps >= 99.5) return (mbps.ToString("0", provider), "Mbps");
        if (mbps >= 9.95) return (mbps.ToString("0.0", provider), "Mbps");
        if (mbps >= 0.9995) return (mbps.ToString("0.00", provider), "Mbps");
        return ((mbps * 1000.0).ToString("0", provider), "kbps");
    }

    /// <summary>A load without the percent sign ("42"); "--" when the value is not known (negative).</summary>
    public static string Percent(double percent, IFormatProvider? provider = null)
    {
        if (double.IsNaN(percent) || percent < 0) return "--";
        return Math.Round(Math.Min(999, percent), MidpointRounding.AwayFromZero).ToString("0", provider ?? CultureInfo.CurrentCulture);
    }

    /// <summary>The meter under a number: 0 to 1 of its width.</summary>
    public static double Fraction(double percent)
    {
        if (double.IsNaN(percent) || percent < 0) return 0;
        return Math.Min(1.0, percent / 100.0);
    }

    private static readonly double[] DialSteps = { 10, 20, 30, 50, 75, 100, 150, 200, 300, 500, 750, 1000, 1500, 2000, 3000, 5000, 7500, 10000 };

    /// <summary>
    /// Speed (in Mbps) at which the ring of the widget is full. It follows what the connection really does (the recent peak plus 5 %),
    /// rounded up to 10, 20, 30, 50, 75, 100, 150, 200... so that the ring does not jump at every change, and never above the speed of the link
    /// (a 100 Mbps cable fills the ring at 100) nor below the peak. At least 10.
    /// </summary>
    public static double DialMax(IEnumerable<double> recent, double current, double linkMbps)
    {
        double peak = Clean(current);
        foreach (double v in recent) peak = Math.Max(peak, Clean(v));
        double wanted = peak + peak / 20.0;
        double max = wanted;   // beyond the last step of the list: full at the peak (plus 5 %) itself
        foreach (double step in DialSteps)
        {
            if (step >= wanted)
            {
                max = step;
                break;
            }
        }
        if (linkMbps > 0 && max > linkMbps) max = Math.Max(linkMbps, peak);
        return Math.Max(10, max);
    }

    /// <summary>How much of the ring is drawn: 0 to 1.</summary>
    public static double DialFraction(double mbps, double max)
    {
        if (max <= 0) return 0;
        return Math.Max(0, Math.Min(1.0, Clean(mbps) / max));
    }

    private static double Clean(double v) => double.IsNaN(v) || double.IsInfinity(v) || v < 0 ? 0 : v;
}
