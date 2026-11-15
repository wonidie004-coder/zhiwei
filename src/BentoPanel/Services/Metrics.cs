using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace BentoPanel.Services;

public static class Metrics
{
    // ── CPU：GetSystemTimes 差值，需要两次采样 ──────────────────────
    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint Low;
        public uint High;
        public ulong Value => ((ulong)High << 32) | Low;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);

    private static ulong _prevIdle;
    private static ulong _prevTotal;
    private static bool _hasPrev;

    public static double CpuPercent()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user))
        {
            return 0;
        }

        // kernel 时间里已经包含 idle，所以总量 = kernel + user
        ulong idleNow = idle.Value;
        ulong totalNow = kernel.Value + user.Value;

        if (!_hasPrev)
        {
            _prevIdle = idleNow;
            _prevTotal = totalNow;
            _hasPrev = true;
            return 0;
        }

        ulong dIdle = idleNow - _prevIdle;
        ulong dTotal = totalNow - _prevTotal;
        _prevIdle = idleNow;
        _prevTotal = totalNow;

        if (dTotal == 0)
        {
            return 0;
        }

        return Math.Clamp((1.0 - (double)dIdle / dTotal) * 100.0, 0, 100);
    }

    // ── 内存：GlobalMemoryStatusEx ─────────────────────────────────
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
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    public static (double UsedGb, double TotalGb, double Percent) Memory()
    {
        var m = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref m))
        {
            return (0, 0, 0);
        }

        double total = m.TotalPhys / 1024.0 / 1024 / 1024;
        double used = (m.TotalPhys - m.AvailPhys) / 1024.0 / 1024 / 1024;
        return (used, total, total <= 0 ? 0 : used / total * 100);
    }

    // ── 存储 ──────────────────────────────────────────────────────
    public static (double FreeGb, double TotalGb, string Name) Disk()
    {
        var root = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
        try
        {
            var d = new DriveInfo(root);
            return (d.AvailableFreeSpace / 1024.0 / 1024 / 1024, d.TotalSize / 1024.0 / 1024 / 1024, root.TrimEnd('\\'));
        }
        catch (Exception)
        {
            return (0, 0, "C:");
        }
    }

    // ── 网络：固定接口求和后取差值 ────────────────────────────────
    private static long _prevRecv;
    private static long _prevSend;
    private static DateTime _prevAt = DateTime.MinValue;

    public static (double DownBps, double UpBps, string Iface) Network()
    {
        long recv = 0, sent = 0;
        string best = "网络";
        long bestSpeed = -1;

        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up)
                {
                    continue;
                }

                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                try
                {
                    var st = ni.GetIPStatistics();
                    recv += st.BytesReceived;
                    sent += st.BytesSent;
                    if (st.BytesReceived > bestSpeed)
                    {
                        bestSpeed = st.BytesReceived;
                        best = ni.Name;
                    }
                }
                catch (NetworkInformationException)
                {
                    // 某些虚拟网卡拿不到统计，跳过
                }
            }
        }
        catch (Exception)
        {
            return (0, 0, best);
        }

        var now = DateTime.UtcNow;
        if (_prevAt == DateTime.MinValue)
        {
            _prevRecv = recv;
            _prevSend = sent;
            _prevAt = now;
            return (0, 0, best);
        }

        double secs = Math.Max(0.2, (now - _prevAt).TotalSeconds);
        double down = Math.Max(0, (recv - _prevRecv) / secs);
        double up = Math.Max(0, (sent - _prevSend) / secs);
        _prevRecv = recv;
        _prevSend = sent;
        _prevAt = now;
        return (down, up, best);
    }

    public static string FormatBytes(double bytesPerSec)
    {
        string[] units = ["B/s", "KB/s", "MB/s", "GB/s"];
        double v = bytesPerSec;
        int i = 0;
        while (v >= 1024 && i < units.Length - 1)
        {
            v /= 1024;
            i++;
        }

        return i <= 1 ? $"{v:F0} {units[i]}" : $"{v:F1} {units[i]}";
    }

    // ── 系统信息 ──────────────────────────────────────────────────
    private static DateTime? _lastBoot;

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int infoClass, out long bootTime, int length, out int returnLength);

    private const int SystemTimeOfDayInformation = 3;

    /// <summary>系统真实的最后启动时间（用 NtQuerySystemInformation，不受快速启动/休眠影响）。</summary>
    public static DateTime LastBootTime
    {
        get
        {
            if (_lastBoot is not null)
            {
                return _lastBoot.Value;
            }

            try
            {
                // SystemTimeOfDayInformation 返回一个 SYSTEM_TIMEOFDAY_INFORMATION 结构，
                // 第一个字段是 BootTime（100ns 间隔，自 1601-01-01 起）。
                // 这里直接读一个 long 拿 BootTime。
                if (NtQuerySystemInformation(SystemTimeOfDayInformation, out long bootTime, sizeof(long), out _) == 0)
                {
                    var boot = DateTime.FromFileTimeUtc(bootTime).ToLocalTime();
                    _lastBoot = boot;
                    return boot;
                }
            }
            catch
            {
                // 失败时回退到 TickCount64（快速启动下可能偏大，但至少有值）
            }

            _lastBoot = DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64);
            return _lastBoot.Value;
        }
    }

    /// <summary>开机时长（真实启动时间到现在的差值）。</summary>
    public static TimeSpan Uptime => DateTime.Now - LastBootTime;

    /// <summary>产品名 / 功能更新版本 / 完整 build（含 UBR）。</summary>
    public static (string Product, string DisplayVersion, string Build) OsParts()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (key is null)
            {
                return ("Windows", "—", "—");
            }

            var product = (key.GetValue("ProductName")?.ToString() ?? "Windows")
                .Replace("Microsoft ", string.Empty).Trim();
            var display = key.GetValue("DisplayVersion")?.ToString() ?? "—";
            var build = key.GetValue("CurrentBuildNumber")?.ToString() ?? "—";
            var ubr = key.GetValue("UBR")?.ToString();
            return (product, display, string.IsNullOrEmpty(ubr) ? build : $"{build}.{ubr}");
        }
        catch (Exception)
        {
            return ("Windows", "—", "—");
        }
    }

    /// <summary>GB 进、人话出：小于 1TB 用 GB，超过用 TB。</summary>
    public static string FormatSize(double gb) =>
        gb >= 1024 ? $"{gb / 1024:F2} TB" : gb >= 100 ? $"{gb:F0} GB" : $"{gb:F1} GB";

    public static string OsName()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            var product = key?.GetValue("ProductName")?.ToString() ?? "Windows";
            product = product.Replace("Microsoft ", string.Empty).Trim();
            var display = key?.GetValue("DisplayVersion")?.ToString();
            return string.IsNullOrEmpty(display) ? product : $"{product} {display}";
        }
        catch (Exception)
        {
            return "Windows";
        }
    }

    public static int ProcessorCount => Environment.ProcessorCount;

    public static string FormatUptime(TimeSpan t) =>
        t.Days > 0 ? $"{t.Days} 天 {t.Hours} 小时" : $"{t.Hours} 小时 {t.Minutes} 分";
}
