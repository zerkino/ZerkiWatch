using System.Runtime.InteropServices;

namespace ZerkiWatch.Core.Monitoring;

/// <summary>Processor load and memory use (Windows APIs GetSystemTimes and GlobalMemoryStatusEx).</summary>
public sealed class SystemSampler
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    private long _idle, _kernel, _user;
    private bool _haveCpu;

    /// <summary>Processor load in percent since the previous call (0 on the first call).</summary>
    public double CpuPercent()
    {
        if (!GetSystemTimes(out long idle, out long kernel, out long user)) return 0;
        double pct = 0;
        if (_haveCpu)
        {
            double total = (kernel - _kernel) + (user - _user);   // the kernel time includes the idle time
            double busy = total - (idle - _idle);
            if (total > 0) pct = Math.Max(0, Math.Min(100, 100.0 * busy / total));
        }
        _idle = idle;
        _kernel = kernel;
        _user = user;
        _haveCpu = true;
        return pct;
    }

    /// <summary>Memory in use, total memory (bytes) and the percentage in use.</summary>
    public (long Used, long Total, double Percent) Memory()
    {
        var m = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref m) || m.TotalPhys == 0) return (0, 0, 0);
        long total = (long)m.TotalPhys;
        long used = total - (long)m.AvailPhys;
        return (used, total, 100.0 * used / total);
    }
}
