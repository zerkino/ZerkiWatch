using System.Runtime.InteropServices;

namespace ZerkiWatch.Core.Net;

/// <summary>Which Windows services run inside which process (so that "svchost" can be shown as the services it hosts).</summary>
public static class ServiceMap
{
    [StructLayout(LayoutKind.Sequential)]
    private struct EnumServiceStatusProcess
    {
        public IntPtr ServiceName;
        public IntPtr DisplayName;
        public int ServiceType, CurrentState, ControlsAccepted, Win32ExitCode, ServiceSpecificExitCode, CheckPoint, WaitHint;
        public int ProcessId;
        public int ServiceFlags;
    }

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenSCManager(string? machine, string? database, int access);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool CloseServiceHandle(IntPtr handle);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool EnumServicesStatusEx(IntPtr scm, int infoLevel, int serviceType, int serviceState, IntPtr buffer, int bufferSize,
        out int bytesNeeded, out int servicesReturned, ref int resumeHandle, string? groupName);

    /// <summary>Running Win32 services that own a process: process id → display names.</summary>
    public static Dictionary<int, List<string>> Running()
    {
        var res = new Dictionary<int, List<string>>();
        IntPtr scm = OpenSCManager(null, null, 0x0004);   // SC_MANAGER_ENUMERATE_SERVICE
        if (scm == IntPtr.Zero) return res;
        try
        {
            int need = 0, count = 0, resume = 0;
            EnumServicesStatusEx(scm, 0, 0x30, 0x1, IntPtr.Zero, 0, out need, out count, ref resume, null);   // asks for the size
            if (need <= 0) return res;
            int size = need + 8192;
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                resume = 0;
                if (!EnumServicesStatusEx(scm, 0, 0x30, 0x1, buf, size, out need, out count, ref resume, null)) return res;
                int stride = Marshal.SizeOf<EnumServiceStatusProcess>();
                for (int i = 0; i < count; i++)
                {
                    EnumServiceStatusProcess e = Marshal.PtrToStructure<EnumServiceStatusProcess>(IntPtr.Add(buf, i * stride));
                    if (e.ProcessId <= 0) continue;
                    string name = Marshal.PtrToStringUni(e.DisplayName) ?? "";
                    if (!res.TryGetValue(e.ProcessId, out List<string>? l)) { l = new List<string>(); res[e.ProcessId] = l; }
                    l.Add(name);
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        finally { CloseServiceHandle(scm); }
        return res;
    }
}
