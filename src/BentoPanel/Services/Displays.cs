using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace BentoPanel.Services;

/// <summary>一台物理显示器。DDC/CI 的句柄在进程内一直持有，别的地方只读缓存值。</summary>
public sealed class Display
{
    public required string Device { get; init; }
    public required string Name { get; init; }
    public required bool Primary { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }

    internal IntPtr Handle { get; set; }

    /// <summary>这块屏认不认 VCP 0x10（亮度）。虚拟屏、部分电视会返回 false。</summary>
    public bool SupportsBrightness { get; internal set; }

    /// <summary>原始亮度值，0–MaxBrightness。</summary>
    public uint Brightness { get; internal set; }

    public uint MaxBrightness { get; internal set; } = 100;

    public int Percent => MaxBrightness == 0 ? 0 : (int)Math.Round(Brightness * 100.0 / MaxBrightness);

    public string Label => $"{(Primary ? "主屏" : "副屏")} · {Name} · {Width}×{Height}";

    public string ShortLabel => $"{(Primary ? "主屏" : "副屏")} · {Name}";
}

/// <summary>
/// DDC/CI：枚举显示器、读写亮度（VCP 0x10）。
/// 写入一次要 50–150ms，所以调用方必须去抖，绝不能逐像素写。
/// </summary>
public static class Displays
{
    private const byte VcpBrightness = 0x10;

    // DDC 句柄不是线程安全的：写操作可能来自 UI 线程的拖动，也可能来自后台防抖
    private static readonly object Gate = new();

    private static List<Display> _all = [];
    private static DateTime _lastRead = DateTime.MinValue;
    private static bool _initialized;

    public static IReadOnlyList<Display> All
    {
        get
        {
            EnsureInit();
            return _all;
        }
    }

    /// <summary>真正能调亮度的屏，弹窗里只显示这些。</summary>
    public static IReadOnlyList<Display> Dimmable =>
        [.. All.Where(d => d.SupportsBrightness)];

    /// <summary>强制重新枚举（显示器插拔后调用）。</summary>
    public static void Reinit()
    {
        Shutdown();
        _initialized = false;
        EnsureInit();
    }

    private static void EnsureInit()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        var list = new List<Display>();

        try
        {
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr monitor, IntPtr hdc, ref Rect rect, IntPtr data) =>
            {
                var info = new MonitorInfoEx { Size = Marshal.SizeOf<MonitorInfoEx>() };
                if (!GetMonitorInfo(monitor, ref info))
                {
                    return true;
                }

                if (IsVirtual(info.Device, out _))
                {
                    return true;
                }

                if (!GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out uint count) || count == 0)
                {
                    return true;
                }

                var physical = new PhysicalMonitor[count];
                if (!GetPhysicalMonitorsFromHMONITOR(monitor, count, physical))
                {
                    return true;
                }

                // 一个 HMONITOR 挂多个物理屏（MST 集显输出）时，代码只取第一个，够用
                var pm = physical[0];
                for (int i = 1; i < physical.Length; i++)
                {
                    DestroyPhysicalMonitor(physical[i].Handle);
                }

                var display = new Display
                {
                    Device = info.Device,
                    Name = CleanName(pm.Description, info.Device),
                    Primary = (info.Flags & 1) != 0,
                    Width = rect.Right - rect.Left,
                    Height = rect.Bottom - rect.Top,
                    Handle = pm.Handle,
                };

                Probe(display);
                list.Add(display);
                return true;
            }, IntPtr.Zero);
        }
        catch (Exception)
        {
            // DDC 整套挂掉也不能让面板起不来
        }

        _all = [.. list.OrderByDescending(d => d.Primary).ThenBy(d => d.Device, StringComparer.OrdinalIgnoreCase)];
        _lastRead = DateTime.UtcNow;
    }

    private static void Probe(Display display)
    {
        try
        {
            if (!GetVCPFeatureAndVCPFeatureReply(display.Handle, VcpBrightness, out _, out uint current, out uint max))
            {
                return;
            }

            if (max == 0)
            {
                return;
            }

            display.MaxBrightness = max;
            display.Brightness = Math.Min(current, max);
            display.SupportsBrightness = true;
        }
        catch (Exception)
        {
            display.SupportsBrightness = false;
        }
    }

    /// <summary>把缓存值刷一遍。DDC 读一次 50ms 起，10 秒刷一次就够。</summary>
    public static void RefreshBrightness(bool force = false)
    {
        EnsureInit();

        if (!force && (DateTime.UtcNow - _lastRead).TotalSeconds < 10)
        {
            return;
        }

        _lastRead = DateTime.UtcNow;

        foreach (var d in _all.Where(d => d.SupportsBrightness))
        {
            try
            {
                if (GetVCPFeatureAndVCPFeatureReply(d.Handle, VcpBrightness, out _, out uint current, out uint max) && max > 0)
                {
                    d.MaxBrightness = max;
                    d.Brightness = Math.Min(current, max);
                }
            }
            catch (Exception)
            {
                // 单屏读失败保留旧值
            }
        }
    }

    /// <summary>写亮度。返回 false 表示这块屏不吃这条命令（关掉 DDC 的屏很常见）。</summary>
    public static bool SetBrightness(Display display, int percent)
    {
        if (!display.SupportsBrightness || display.MaxBrightness == 0)
        {
            return false;
        }

        int clamped = Math.Clamp(percent, 0, 100);

        // 下限保护：拖到 0 会导致部分屏黑到看不见、再也调不回来
        clamped = Math.Max(clamped, 5);

        uint raw = (uint)Math.Round(clamped / 100.0 * display.MaxBrightness);

        try
        {
            lock (Gate)
            {
                if (!SetVCPFeature(display.Handle, VcpBrightness, raw))
                {
                    return false;
                }
            }

            display.Brightness = raw;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>读回真实值，校正拖动结束后的显示。</summary>
    public static int ReadBrightness(Display display)
    {
        try
        {
            lock (Gate)
            {
                if (GetVCPFeatureAndVCPFeatureReply(display.Handle, VcpBrightness, out _, out uint current, out uint max) && max > 0)
                {
                    display.MaxBrightness = max;
                    display.Brightness = Math.Min(current, max);
                }
            }
        }
        catch (Exception)
        {
            // 保持旧值
        }

        return display.Percent;
    }

    public static void Shutdown()
    {
        foreach (var d in _all)
        {
            if (d.Handle != IntPtr.Zero)
            {
                try
                {
                    DestroyPhysicalMonitor(d.Handle);
                }
                catch (Exception)
                {
                    // 进程退出时无所谓
                }

                d.Handle = IntPtr.Zero;
            }
        }

        _all = [];
    }

    /// <summary>
    /// 优先用显示设备自己报的名字（"SKG H27V22"），
    /// PHYSICAL_MONITOR 的描述经常只是 "Generic PnP Monitor"，不能当型号用。
    /// </summary>
    private static string CleanName(string description, string device)
    {
        var info = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
        if (EnumDisplayDevices(device, 0, ref info, 0))
        {
            var fromEdid = EdidName(info.DeviceID);
            if (!string.IsNullOrEmpty(fromEdid))
            {
                return fromEdid;
            }

            var friendly = info.DeviceString?.Trim();
            if (!string.IsNullOrEmpty(friendly) && !friendly.Contains("Generic", StringComparison.OrdinalIgnoreCase))
            {
                return friendly;
            }
        }

        var name = description?.Trim();
        if (string.IsNullOrEmpty(name) || name.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            return device.Replace(@"\\.\", string.Empty);
        }

        return name;
    }

    /// <summary>向日葵/ToDesk 之类的虚拟屏不能出现在亮度列表里。</summary>
    private static bool IsVirtual(string device, out string adapter)
    {
        adapter = AdapterOf(device);
        string haystack = $"{device} {adapter}".ToUpperInvariant();

        string[] blocked =
        [
            "ORAY", "SUNLOGIN", "向日葵", "PARSEC", "IDD", "VIRTUAL", "MIRROR",
            "SPLASHTOP", "ANYDESK", "TODESK", "RUSTDESK", "REMOTE",
        ];

        return blocked.Any(k => haystack.Contains(k, StringComparison.Ordinal));
    }

    /// <summary>
    /// 从 EDID 里抠显示器型号：DeviceID 形如 MONITOR\SKG2722\{guid}\0001，
    /// 再到注册表里找这块屏的 EDID 二进制，取 0xFC 描述块里的名字。
    /// Windows 对大部分第三方屏只报 "Generic PnP Monitor"，只能这么绕。
    /// </summary>
    private static string EdidName(string deviceId)
    {
        try
        {
            var parts = deviceId.Split('\\');
            if (parts.Length < 2)
            {
                return string.Empty;
            }

            using var root = Registry.LocalMachine.OpenSubKey(
                $@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{parts[1]}");

            if (root is null)
            {
                return string.Empty;
            }

            foreach (var instance in root.GetSubKeyNames())
            {
                using var parameters = root.OpenSubKey($@"{instance}\Device Parameters");
                if (parameters?.GetValue("EDID") is byte[] edid)
                {
                    var name = ParseEdidName(edid);
                    if (!string.IsNullOrEmpty(name))
                    {
                        return name;
                    }
                }
            }
        }
        catch (Exception)
        {
            // 注册表读不到就退回系统给的名字
        }

        return string.Empty;
    }

    private static string ParseEdidName(byte[] edid)
    {
        if (edid.Length < 128)
        {
            return string.Empty;
        }

        // 四个 18 字节描述块从偏移 54 开始，0xFC 表示"显示器名称"
        for (int offset = 54; offset <= 108; offset += 18)
        {
            if (edid[offset] != 0 || edid[offset + 1] != 0 || edid[offset + 3] != 0xFC)
            {
                continue;
            }

            var text = new StringBuilder();
            for (int i = 5; i < 18; i++)
            {
                byte b = edid[offset + i];
                if (b is 0x0A or 0)
                {
                    break;
                }

                text.Append((char)b);
            }

            var name = text.ToString().Trim();
            if (name.Length > 0)
            {
                // EDID 的厂商代码（3 个字母）不在名称里，补在前面才对得上设计稿的 "SKG H27V22"
                int vendor = (edid[8] << 8) | edid[9];
                var letters = new string(
                [
                    (char)(((vendor >> 10) & 0x1F) + 'A' - 1),
                    (char)(((vendor >> 5) & 0x1F) + 'A' - 1),
                    (char)((vendor & 0x1F) + 'A' - 1),
                ]);

                bool valid = letters.All(c => c is >= 'A' and <= 'Z');
                return valid && !name.StartsWith(letters, StringComparison.OrdinalIgnoreCase)
                    ? $"{letters} {name}"
                    : name;
            }
        }

        return string.Empty;
    }

    /// <summary>"\\.\DISPLAY1" → 显卡名（"OrayIddDriver Device" / "NVIDIA GeForce RTX 3060"）。</summary>
    private static string AdapterOf(string device)
    {
        var info = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };

        for (uint i = 0; EnumDisplayDevices(null, i, ref info, 0); i++)
        {
            if (string.Equals(info.DeviceName, device, StringComparison.OrdinalIgnoreCase))
            {
                return info.DeviceString ?? string.Empty;
            }

            info.Size = Marshal.SizeOf<DisplayDevice>();
        }

        return string.Empty;
    }

    // ── P/Invoke ─────────────────────────────────────────────────

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Device;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int Size;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceString;

        public uint StateFlags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceID;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PhysicalMonitor
    {
        public IntPtr Handle;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
    }

    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, ref Rect rect, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfoEx info);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(string? device, uint index, ref DisplayDevice info, uint flags);

    [DllImport("dxva2.dll", SetLastError = true)]
    private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);

    [DllImport("dxva2.dll", SetLastError = true)]
    private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count, [Out] PhysicalMonitor[] monitors);

    [DllImport("dxva2.dll", SetLastError = true)]
    private static extern bool DestroyPhysicalMonitor(IntPtr monitor);

    [DllImport("dxva2.dll", SetLastError = true)]
    private static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr monitor, byte code, out uint type, out uint current, out uint max);

    [DllImport("dxva2.dll", SetLastError = true)]
    private static extern bool SetVCPFeature(IntPtr monitor, byte code, uint value);
}
