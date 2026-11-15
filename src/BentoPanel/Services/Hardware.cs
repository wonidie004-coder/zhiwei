using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace BentoPanel.Services;

/// <summary>一个分区：盘符 + 卷标 + 已用/总量。</summary>
public readonly record struct DriveSlice(string Letter, string Label, double UsedGb, double TotalGb)
{
    public double Percent => TotalGb <= 0 ? 0 : UsedGb / TotalGb * 100;
}

/// <summary>内存详情：已用/总量/提交/分页。</summary>
public readonly record struct MemoryDetail(
    double UsedGb, double TotalGb, double AvailGb,
    double CommitUsedGb, double CommitLimitGb, double PagefileGb)
{
    public double Percent => TotalGb <= 0 ? 0 : UsedGb / TotalGb * 100;
}

/// <summary>
/// B 段硬件详情：CPU 型号与每核占用、分区、版本细节。
/// 全部只读、同步、无副作用；单个失败只影响自己那一格，不抛给调用方。
/// </summary>
public static class Hardware
{
    // ── CPU 型号 / 物理核 ──────────────────────────────────────────

    private static string? _model;
    private static int _cores;
    private static bool _cpuReady;

    /// <summary>裁短过的型号名，卡片上显示用。</summary>
    public static string CpuModel
    {
        get
        {
            EnsureCpu();
            return _model!;
        }
    }

    /// <summary>物理核数（不含超线程）。</summary>
    public static int PhysicalCores
    {
        get
        {
            EnsureCpu();
            return _cores;
        }
    }

    /// <summary>逻辑核数 = 每核小竖条的条数。</summary>
    public static int LogicalCores => Environment.ProcessorCount;

    private static void EnsureCpu()
    {
        if (_cpuReady)
        {
            return;
        }

        _cpuReady = true;

        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            var raw = (key?.GetValue("ProcessorNameString")?.ToString() ?? "未知处理器").Trim();
            _model = Shorten(raw);
        }
        catch (Exception)
        {
            _model = "未知处理器";
        }

        _cores = CountPhysicalCores();
        if (_cores <= 0)
        {
            _cores = LogicalCores;
        }
    }

    /// <summary>"AMD Ryzen 7 5800X 8-Core Processor" → "Ryzen 7 5800X"。</summary>
    private static string Shorten(string raw)
    {
        string s = raw
            .Replace("(R)", string.Empty)
            .Replace("(TM)", string.Empty)
            .Replace("CPU ", string.Empty)
            .Replace("Processor", string.Empty)
            .Replace("  ", " ")
            .Trim();

        foreach (var prefix in new[] { "AMD ", "Intel ", "Genuine " })
        {
            if (s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                s = s[prefix.Length..];
            }
        }

        // 去掉 "8-Core" / "12-Core" 这类核心数后缀，核心数另有一行显示
        var parts = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > 1 && parts[^1].EndsWith("-Core", StringComparison.OrdinalIgnoreCase))
        {
            s = string.Join(' ', parts[..^1]);
        }

        return string.IsNullOrWhiteSpace(s) ? raw : s.Trim();
    }

    /// <summary>
    /// 用 GetLogicalProcessorInformationEx 数 RelationProcessorCore 的条目。
    /// 只按每条的 Size 往后跳，不解析联合体，所以结构对齐不会出错。
    /// </summary>
    private static int CountPhysicalCores()
    {
        try
        {
            uint length = 0;
            GetLogicalProcessorInformationEx(0, IntPtr.Zero, ref length);
            if (length == 0)
            {
                return 0;
            }

            IntPtr buffer = Marshal.AllocHGlobal((int)length);
            try
            {
                if (!GetLogicalProcessorInformationEx(0, buffer, ref length))
                {
                    return 0;
                }

                int count = 0;
                int offset = 0;
                while (offset + 8 <= length)
                {
                    int size = Marshal.ReadInt32(buffer, offset + 4);
                    if (size <= 0 || offset + size > length)
                    {
                        break;
                    }

                    count++;
                    offset += size;
                }

                return count;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch (Exception)
        {
            return 0;
        }
    }

    // ── 每核占用：NtQuerySystemInformation(SystemProcessorPerformanceInformation) ──

    private const int SystemProcessorPerformanceInformation = 8;

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessorPerformance
    {
        public long IdleTime;
        public long KernelTime;
        public long UserTime;
        public long DpcTime;
        public long InterruptTime;
        public uint InterruptCount;
    }

    private static ProcessorPerformance[] _prev = [];
    private static byte[] _coreBuffer = [];
    private static bool _hasPrev;

    /// <summary>每逻辑核的占用百分比，长度 = Environment.ProcessorCount。首次调用返回全 0。</summary>
    public static double[] PerCore()
    {
        int n = LogicalCores;
        int unit = Marshal.SizeOf<ProcessorPerformance>();
        int need = n * unit;

        if (_coreBuffer.Length < need)
        {
            _coreBuffer = new byte[need];
        }

        var result = new double[n];

        try
        {
            if (NtQuerySystemInformation(SystemProcessorPerformanceInformation, _coreBuffer, need, out _) != 0)
            {
                return result;
            }

            var now = MemoryMarshal.Cast<byte, ProcessorPerformance>(_coreBuffer.AsSpan(0, need));
            for (int i = 0; i < n && i < now.Length; i++)
            {
                long idle = now[i].IdleTime;
                long total = now[i].KernelTime + now[i].UserTime;

                if (_hasPrev && _prev.Length == n)
                {
                    long dIdle = idle - _prev[i].IdleTime;
                    long dTotal = total - (_prev[i].KernelTime + _prev[i].UserTime);
                    result[i] = dTotal <= 0 ? 0 : Math.Clamp((1.0 - (double)dIdle / dTotal) * 100.0, 0, 100);
                }
            }

            _prev = now.ToArray();
            _hasPrev = true;
        }
        catch (Exception)
        {
            return result;
        }

        return result;
    }

    // ── 主频：CallNtPowerInformation(ProcessorInformation)，不用 WMI ──

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerInformation
    {
        public uint Number;
        public uint MaxMhz;
        public uint CurrentMhz;
        public uint MhzLimit;
        public uint MaxIdleState;
        public uint CurrentIdleState;
    }

    private static double _ghzCache;
    private static DateTime _ghzAt = DateTime.MinValue;

    /// <summary>当前平均主频（GHz）。每秒最多查一次，取不到就回落到注册表标称值。</summary>
    public static double CpuGhz()
    {
        if ((DateTime.UtcNow - _ghzAt).TotalSeconds < 1)
        {
            return _ghzCache;
        }

        _ghzAt = DateTime.UtcNow;
        double value = QueryPowerMhz(out _);
        _ghzCache = value > 0 ? value : NominalGhz();
        return _ghzCache;
    }

    /// <summary>排查用：直接返回一次原始查询结果（状态码 + 平均 MHz，0 表示查询失败）。</summary>
    internal static (int Status, double Mhz) DebugPower()
    {
        double mhz = QueryPowerMhz(out int status);
        return (status, mhz);
    }

    /// <summary>
    /// 主频是不是"活的"。台式机上 Windows 常常一直报标称频率（实测 14700KF 加满负载也不变），
    /// 这时候就不该假装它是实时值，界面上写成"基准 x.xx GHz"。
    /// </summary>
    public static bool CpuGhzLive
    {
        get
        {
            double nominal = NominalGhz();
            return nominal <= 0 || Math.Abs(CpuGhz() - nominal) > 0.05;
        }
    }

    private static double QueryPowerMhz(out int status)
    {
        status = -1;

        try
        {
            int n = LogicalCores;
            int unit = Marshal.SizeOf<PowerInformation>();
            var buffer = new byte[n * unit];
            var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);

            try
            {
                status = CallNtPowerInformation(11, IntPtr.Zero, 0, handle.AddrOfPinnedObject(), buffer.Length);
                if (status != 0)
                {
                    return 0;
                }

                var span = MemoryMarshal.Cast<byte, PowerInformation>(buffer.AsSpan());
                long sum = 0;
                int used = 0;

                for (int i = 0; i < span.Length; i++)
                {
                    if (span[i].CurrentMhz > 0)
                    {
                        sum += span[i].CurrentMhz;
                        used++;
                    }
                }

                return used == 0 ? 0 : sum / (double)used / 1000.0;
            }
            finally
            {
                handle.Free();
            }
        }
        catch (Exception)
        {
            return 0;
        }
    }

    private static double NominalGhz()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            if (key?.GetValue("~MHz") is int mhz && mhz > 0)
            {
                return mhz / 1000.0;
            }
        }
        catch (Exception)
        {
            // 读不到就算了
        }

        return 0;
    }

    // ── 内存详情 ──────────────────────────────────────────────────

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

    public static MemoryDetail Memory()
    {
        var m = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref m))
        {
            return default;
        }

        const double ToGb = 1.0 / 1024 / 1024 / 1024;
        double total = m.TotalPhys * ToGb;
        double avail = m.AvailPhys * ToGb;
        double used = total - avail;

        // 提交量 = 页面文件已用；分页文件占用 = 提交量中超出物理内存的那部分
        double commitUsed = (m.TotalPageFile - m.AvailPageFile) * ToGb;
        double commitLimit = m.TotalPageFile * ToGb;
        double pagefile = Math.Max(0, commitUsed - used);

        return new MemoryDetail(used, total, avail, commitUsed, commitLimit, pagefile);
    }

    // ── 分区 ──────────────────────────────────────────────────────

    /// <summary>固定磁盘（跳过光驱、U 盘、内存盘），按盘符排序。</summary>
    public static DriveSlice[] Drives()
    {
        var list = new List<DriveSlice>();

        try
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady)
                    {
                        continue;
                    }

                    double total = d.TotalSize / 1024.0 / 1024 / 1024;
                    if (total < 1)
                    {
                        continue;
                    }

                    double free = d.AvailableFreeSpace / 1024.0 / 1024 / 1024;
                    list.Add(new DriveSlice(d.Name.TrimEnd('\\'), Label(d), total - free, total));
                }
                catch (Exception)
                {
                    // 单个盘读不到就跳过（BitLocker 锁定、权限不足）
                }
            }
        }
        catch (Exception)
        {
            return [];
        }

        return [.. list.OrderBy(x => x.Letter, StringComparer.OrdinalIgnoreCase)];
    }

    private static string Label(DriveInfo drive)
    {
        try
        {
            var name = drive.VolumeLabel?.Trim();
            return string.IsNullOrEmpty(name) ? "本地磁盘" : name;
        }
        catch (Exception)
        {
            return "本地磁盘";
        }
    }

    // ── 版本细节 ──────────────────────────────────────────────────

    /// <summary>产品名 / 版本名（专业版）/ 功能更新 / 完整 build / 安装日期。</summary>
    public static (string Product, string Edition, string DisplayVersion, string Build, DateTime? Installed) OsDetail()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (key is null)
            {
                return ("Windows", "—", "—", "—", null);
            }

            var product = (key.GetValue("ProductName")?.ToString() ?? "Windows")
                .Replace("Microsoft ", string.Empty)
                .Trim();
            product = StripEdition(product);
            var edition = EditionName(key.GetValue("EditionID")?.ToString());
            var display = key.GetValue("DisplayVersion")?.ToString() ?? "—";
            var build = key.GetValue("CurrentBuildNumber")?.ToString() ?? "—";
            var ubr = key.GetValue("UBR")?.ToString();

            if (!string.IsNullOrEmpty(ubr))
            {
                build = $"{build}.{ubr}";
            }

            DateTime? installed = null;
            if (key.GetValue("InstallTime") is long fileTime && fileTime > 0)
            {
                try
                {
                    installed = DateTime.FromFileTimeUtc(fileTime).ToLocalTime();
                }
                catch (ArgumentOutOfRangeException)
                {
                    installed = null;
                }
            }
            else if (key.GetValue("InstallDate") is int unix && unix > 0)
            {
                installed = DateTimeOffset.FromUnixTimeSeconds(unix).LocalDateTime;
            }

            return (product, edition, display, build, installed);
        }
        catch (Exception)
        {
            return ("Windows", "—", "—", "—", null);
        }
    }

    /// <summary>
    /// 英文系统的 ProductName 是 "Windows 10 Pro"，而版本名会另起一列写"专业版"，
    /// 不剥掉就会显示成 "Windows 10 Pro 专业版"。
    /// </summary>
    private static string StripEdition(string product)
    {
        string[] suffixes =
        [
            " Pro for Workstations", " Pro Education", " Pro", " Home Single Language",
            " Home", " Enterprise", " Education", " IoT", " S", " N",
        ];

        foreach (var suffix in suffixes)
        {
            if (product.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return product[..^suffix.Length].Trim();
            }
        }

        return product;
    }

    private static string EditionName(string? editionId) => editionId switch
    {
        "Core" => "家庭版",
        "CoreSingleLanguage" => "家庭单语言版",
        "CoreCountrySpecific" => "家庭中文版",
        "Professional" => "专业版",
        "ProfessionalN" => "专业版 N",
        "ProfessionalWorkstation" => "专业工作站版",
        "Enterprise" => "企业版",
        "EnterpriseS" => "企业版 LTSC",
        "Education" => "教育版",
        "IoTEnterprise" => "IoT 企业版",
        null or "" => "—",
        _ => editionId,
    };

    // ── P/Invoke ─────────────────────────────────────────────────

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetLogicalProcessorInformationEx(
        int relationshipType, IntPtr buffer, ref uint returnedLength);

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(
        int infoClass, byte[] info, int length, out int returnLength);

    [DllImport("powrprof.dll")]
    private static extern int CallNtPowerInformation(
        int level, IntPtr input, int inputSize, IntPtr output, int outputSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}
