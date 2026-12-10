using Microsoft.Win32;

namespace ZerkiWatch.Core.Monitoring;

/// <summary>Name and video memory of the graphics card, read from the Windows registry (where the driver writes them).</summary>
public sealed record GpuAdapter(string Name, double MemoryBytes);

public static class GpuInfo
{
    private const string DisplayClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    /// <summary>The adapter with the most memory (a computer with two cards shows the main one), or null when the registry says nothing.</summary>
    public static GpuAdapter? ReadBest()
    {
        try
        {
            using RegistryKey? cls = Registry.LocalMachine.OpenSubKey(DisplayClass);
            if (cls == null) return null;
            double bestSize = 0;
            string bestName = "";
            string firstName = "";
            foreach (string sub in cls.GetSubKeyNames())
            {
                if (sub.Length != 4 || !sub.All(char.IsAsciiDigit)) continue;
                try
                {
                    using RegistryKey? k = cls.OpenSubKey(sub);
                    if (k == null) continue;
                    string name = (k.GetValue("DriverDesc") as string ?? "").Trim();
                    if (firstName.Length == 0 && name.Length > 0) firstName = name;
                    double size = Size(k.GetValue("HardwareInformation.qwMemorySize") ?? k.GetValue("HardwareInformation.MemorySize"));
                    if (size > bestSize)
                    {
                        bestSize = size;
                        bestName = name;
                    }
                }
                catch
                {
                    // one unreadable entry must not hide the others
                }
            }
            if (bestSize > 0) return new GpuAdapter(bestName, bestSize);
            return firstName.Length > 0 ? new GpuAdapter(firstName, 0) : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>The registry stores the size as a number (DWORD or QWORD) or as raw bytes depending on the driver.</summary>
    internal static double Size(object? value)
    {
        switch (value)
        {
            case byte[] bytes:
                var buffer = new byte[8];
                Array.Copy(bytes, buffer, Math.Min(bytes.Length, 8));
                return BitConverter.ToUInt64(buffer, 0);
            case long l:
                return l > 0 ? l : 0;
            case int i:
                return i >= 0 ? i : i + 4294967296.0;   // a DWORD above 2 GB comes back negative
            case uint u:
                return u;
            case string s:
                return double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d) && d > 0 ? d : 0;
            default:
                return 0;
        }
    }
}
