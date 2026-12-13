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
}
