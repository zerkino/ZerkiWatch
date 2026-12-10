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

    /// <summary>Size with the unit of the language: 512 Ko, 1.5 Mo, 12.34 Go, 1.20 To (port of Format-Bytes).</summary>
    /// <param name="unit">Gives the text of a unit from its language key: unit.k, unit.m, unit.g, unit.t.</param>
    public static string FormatBytes(double bytes, Func<string, string> unit, IFormatProvider? provider = null)
    {
        provider ??= CultureInfo.CurrentCulture;
        const double Kb = 1024.0;
        const double Mb = Kb * 1024.0;
        const double Gb = Mb * 1024.0;
        const double Tb = Gb * 1024.0;
        if (bytes >= Tb) return (bytes / Tb).ToString("0.00", provider) + " " + unit("unit.t");
        if (bytes >= Gb) return (bytes / Gb).ToString("0.00", provider) + " " + unit("unit.g");
        if (bytes >= Mb) return (bytes / Mb).ToString("0.0", provider) + " " + unit("unit.m");
        return (bytes / Kb).ToString("0", provider) + " " + unit("unit.k");
    }

    /// <summary>Space of a disk as the PowerShell version shows it: "301 / 466 Go", or with one decimal from 1 To: "1.2 / 1.8 To" (port of Format-DiskPair).</summary>
    public static string FormatDiskPair(double used, double total, Func<string, string> unit, IFormatProvider? provider = null)
    {
        provider ??= CultureInfo.CurrentCulture;
        const double Gb = 1024.0 * 1024.0 * 1024.0;
        const double Tb = Gb * 1024.0;
        if (total >= Tb) return (used / Tb).ToString("0.0", provider) + " / " + (total / Tb).ToString("0.0", provider) + " " + unit("unit.t");
        return (used / Gb).ToString("0", provider) + " / " + (total / Gb).ToString("0", provider) + " " + unit("unit.g");
    }
}
