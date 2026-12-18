using System.Globalization;

namespace ZerkiWatch.Core.History;

/// <summary>
/// One minute of the history: the average speeds (Mbps) and loads (percent) of that minute, and the bytes received and sent during it.
/// The line in history.csv is the one of the PowerShell version, so that both versions read the same file:
/// <c>yyyyMMddHHmm,dl,ul,cpu,ram,gpu,rx,tx</c> in the local time of the PC (gpu is -1 when Windows gives no load for the graphics card).
/// </summary>
public readonly record struct MinuteRecord(DateTime Minute, double DlMbps, double UlMbps, double Cpu, double Ram, double Gpu, double RxBytes, double TxBytes)
{
    public const string Stamp = "yyyyMMddHHmm";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public string ToLine()
    {
        return Minute.ToString(Stamp, Inv) + ","
            + DlMbps.ToString("0.000", Inv) + "," + UlMbps.ToString("0.000", Inv) + ","
            + Cpu.ToString("0.0", Inv) + "," + Ram.ToString("0.0", Inv) + "," + Gpu.ToString("0.0", Inv) + ","
            + RxBytes.ToString("0", Inv) + "," + TxBytes.ToString("0", Inv);
    }

    /// <summary>False for a line that is not a record (too short, unreadable date or number): such lines are simply left out.</summary>
    public static bool TryParse(string line, out MinuteRecord record)
    {
        record = default;
        string[] p = line.Split(',');
        if (p.Length < 8) return false;
        if (!DateTime.TryParseExact(p[0].Trim(), Stamp, Inv, DateTimeStyles.None, out DateTime minute)) return false;
        var v = new double[7];
        for (int i = 0; i < 7; i++)
        {
            if (!double.TryParse(p[i + 1], NumberStyles.Float, Inv, out v[i])) return false;
            if (double.IsNaN(v[i]) || double.IsInfinity(v[i])) return false;
        }
        record = new MinuteRecord(minute, v[0], v[1], v[2], v[3], v[4], v[5], v[6]);
        return true;
    }

    /// <summary>The whole minutes since 2020-01-01 (the unit of the buckets of the charts).</summary>
    public static long IndexOf(DateTime minute) => (long)Math.Floor((minute - Epoch).TotalMinutes);

    public static readonly DateTime Epoch = new(2020, 1, 1);
}

/// <summary>Bytes received and sent.</summary>
public readonly record struct Bytes(double Rx, double Tx)
{
    public double Total => Rx + Tx;
}

/// <summary>What was received and sent during one day (local date).</summary>
public sealed record DayTotal(DateTime Day, double Rx, double Tx)
{
    public double Total => Rx + Tx;
}

/// <summary>What was received and sent during one month (first day of the month).</summary>
public sealed record MonthTotal(DateTime Month, double Rx, double Tx)
{
    public double Total => Rx + Tx;
}
