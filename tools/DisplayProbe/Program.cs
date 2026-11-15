using System.Runtime.InteropServices;
using System.Text;

// 只读探针：枚举所有显示器，逐个试探 DDC/CI 亮度能力。不写入任何值。
internal static class Program
{
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PHYSICAL_MONITOR
    {
        public IntPtr hPhysicalMonitor;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szPhysicalMonitorDescription;
    }

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref RECT rect, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX info);

    [DllImport("dxva2.dll")]
    private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint count);

    [DllImport("dxva2.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint count, [Out] PHYSICAL_MONITOR[] array);

    [DllImport("dxva2.dll")]
    private static extern bool DestroyPhysicalMonitors(uint count, PHYSICAL_MONITOR[] array);

    [DllImport("dxva2.dll")]
    private static extern bool GetMonitorBrightness(IntPtr h, out uint min, out uint current, out uint max);

    [DllImport("dxva2.dll")]
    private static extern bool GetMonitorCapabilities(IntPtr h, out uint caps, out uint colorTemps);

    [DllImport("dxva2.dll")]
    private static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte code, out uint type, out uint current, out uint max);

    private const uint MonitorinfofPrimary = 0x1;
    private const uint McCapsBrightness = 0x00000002;

    private static void Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.WriteLine($"物理屏探测 · {DateTime.Now:HH:mm:ss}");
        Console.WriteLine(new string('-', 72));

        int index = 0;
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr hdc, ref RECT r, IntPtr d) =>
        {
            index++;
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            GetMonitorInfo(h, ref mi);

            int w = r.Right - r.Left;
            int hh = r.Bottom - r.Top;
            bool primary = (mi.dwFlags & MonitorinfofPrimary) != 0;

            Console.WriteLine($"[{index}] {mi.szDevice}  {w}x{hh} @ {r.Left},{r.Top}{(primary ? "  (主屏)" : string.Empty)}");

            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(h, out uint n) || n == 0)
            {
                Console.WriteLine("    ✗ 取不到物理显示器句柄");
                return true;
            }

            var arr = new PHYSICAL_MONITOR[n];
            if (!GetPhysicalMonitorsFromHMONITOR(h, n, arr))
            {
                Console.WriteLine("    ✗ GetPhysicalMonitorsFromHMONITOR 失败");
                return true;
            }

            try
            {
                foreach (var pm in arr)
                {
                    bool hasCaps = GetMonitorCapabilities(pm.hPhysicalMonitor, out uint caps, out uint colorTemps);
                    bool hasBright = GetMonitorBrightness(pm.hPhysicalMonitor, out uint min, out uint cur, out uint max);
                    bool hasVcp = GetVCPFeatureAndVCPFeatureReply(pm.hPhysicalMonitor, 0x10, out _, out uint vcpCur, out uint vcpMax);

                    Console.WriteLine($"    name : {pm.szPhysicalMonitorDescription}");
                    Console.WriteLine($"    caps : {(hasCaps ? $"0x{caps:X4}" : "读不到")}{(hasCaps && (caps & McCapsBrightness) != 0 ? "  (声明支持亮度)" : string.Empty)}");
                    Console.WriteLine($"    DDC  : GetMonitorBrightness={(hasBright ? "OK" : "FAIL")}" +
                                      (hasBright ? $"  范围 {min}~{max}  当前 {cur}  归一化 {Pct(cur, min, max):F0}%" : string.Empty));
                    Console.WriteLine($"    VCP  : 0x10(亮度)={(hasVcp ? $"OK  {vcpCur}/{vcpMax}" : "FAIL")}");
                }
            }
            finally
            {
                DestroyPhysicalMonitors(n, arr);
            }

            return true;
        }, IntPtr.Zero);

        Console.WriteLine(new string('-', 72));
        Console.WriteLine($"共 {index} 个逻辑显示器");
    }

    private static double Pct(uint cur, uint min, uint max) =>
        max <= min ? 0 : (cur - min) * 100.0 / (max - min);
}
