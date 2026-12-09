using ZerkiWatch.Core.Formatting;
using ZerkiWatch.Core.Localization;

namespace ZerkiWatch;

/// <summary>Numbers as the screens show them (unit names and decimal separator of the chosen language).</summary>
internal static class Fmt
{
    public static string Bytes(double value) => Units.FormatBytes(value, Lang.T, Lang.Culture);

    public static string Link(double mbps)
    {
        if (mbps <= 0) return Lang.T("tip.unknown");
        if (mbps >= 1000) return (mbps / 1000).ToString("0.#", Lang.Culture) + " Gbps";
        return mbps.ToString("0", Lang.Culture) + " Mbps";
    }
}
