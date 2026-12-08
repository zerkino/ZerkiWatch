using System.Globalization;

namespace ZerkiWatch.Core.Formatting;

/// <summary>Number formatting shared by every screen (port of Format-Mbps and Format-AppRate of the PowerShell version).</summary>
public static class Units
{
    /// <summary>Speed in Mbps with three significant figures: 123, 12.3, 1.23.</summary>
    public static string FormatMbps(double v, IFormatProvider? provider = null)
    {
        provider ??= CultureInfo.CurrentCulture;
        if (v >= 100) return v.ToString("0", provider);
        if (v >= 10) return v.ToString("0.0", provider);
        return v.ToString("0.00", provider);
    }

    /// <summary>Rate of one application or service in Mbps. The unit follows the size, so that a few bytes stay readable instead of showing 0.00.</summary>
    public static string FormatAppRate(double mbps, IFormatProvider? provider = null)
    {
        if (mbps <= 0) return "--";
        if (mbps >= 0.9995) return FormatMbps(mbps, provider) + " Mbps";
        double k = mbps * 1000.0;
        if (k >= 0.9995) return FormatMbps(k, provider) + " kbps";
        double bps = Math.Max(1.0, Math.Round(k * 1000.0));
        return bps.ToString("0", provider ?? CultureInfo.CurrentCulture) + " bps";
    }
}
