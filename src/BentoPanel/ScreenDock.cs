using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace BentoPanel;

/// <summary>
/// 用 Win32 物理像素坐标给"停靠窗口"（卡片管理、透明度条）定位。
/// 为什么不直接用 Window.Left/Top + VirtualScreen？因为 per-monitor DPI 下，
/// WPF 的 DIP 坐标和物理像素会错位，副屏缩放 ≠ 主屏缩放时直接相减就是错的。
/// 这里统一走 GetWindowRect / EnumDisplayMonitors 的物理像素坐标，
/// 再把结果换算回 DIP 设给窗口，稳。
/// </summary>
internal static class ScreenDock
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    /// <summary>
    /// 算一个窗口应该停在哪个物理位置，好让它在看板左/右侧的空旷处、跟看板顶部对齐。
    /// 返回 DIP 坐标（已按看板所在屏的 DPI 换算）。
    /// </summary>
    public static (double LeftDip, double TopDip) DockBeside(Window owner, double widthDip, double heightDip)
    {
        var hwnd = new WindowInteropHelper(owner).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return (owner.Left, owner.Top);
        }

        double dpi = DpiOf(owner);

        GetWindowRect(hwnd, out var ownerPhys);
        var monitors = EnumerateMonitors();

        // 整个虚拟桌面（物理）
        int vLeft = monitors.Min(m => m.Left);
        int vTop = monitors.Min(m => m.Top);
        int vRight = monitors.Max(m => m.Right);
        int vBottom = monitors.Max(m => m.Bottom);

        double wPhys = widthDip * dpi;
        double hPhys = heightDip * dpi;

        // 看板左边 vs 右边的空闲，贴空间大的一侧
        double leftGap = ownerPhys.Left - vLeft;
        double rightGap = vRight - ownerPhys.Right;

        double leftPhys;
        if (leftGap >= rightGap)
        {
            leftPhys = ownerPhys.Left - wPhys - GapPhys(dpi);
            if (leftPhys < vLeft + 8 * dpi)
            {
                leftPhys = vLeft + 8 * dpi;
            }
        }
        else
        {
            leftPhys = ownerPhys.Right + GapPhys(dpi);
            if (leftPhys + wPhys > vRight - 8 * dpi)
            {
                leftPhys = vRight - wPhys - 8 * dpi;
            }
        }

        // 垂直：跟看板顶部对齐，夹在虚拟桌面内
        double topPhys = ownerPhys.Top;
        topPhys = Math.Clamp(topPhys, vTop + 8 * dpi, Math.Max(vTop + 8 * dpi, vBottom - hPhys - 8 * dpi));

        return (leftPhys / dpi, topPhys / dpi);
    }

    /// <summary>
    /// 算一个窗口应该停在看板正下方（透明度长条）。放不下就翻到看板顶边上方。
    /// 返回 DIP 坐标。
    /// </summary>
    public static (double LeftDip, double TopDip) DockBelow(Window owner, double widthDip, double heightDip)
    {
        var hwnd = new WindowInteropHelper(owner).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return (owner.Left, owner.Top + owner.ActualHeight);
        }

        double dpi = DpiOf(owner);

        GetWindowRect(hwnd, out var ownerPhys);
        var monitors = EnumerateMonitors();

        int vLeft = monitors.Min(m => m.Left);
        int vTop = monitors.Min(m => m.Top);
        int vRight = monitors.Max(m => m.Right);
        int vBottom = monitors.Max(m => m.Bottom);

        double wPhys = widthDip * dpi;
        double hPhys = heightDip * dpi;

        // 水平：跟看板左边缘对齐，夹在虚拟桌面内
        double leftPhys = ownerPhys.Left;
        leftPhys = Math.Clamp(leftPhys, vLeft + 8 * dpi, Math.Max(vLeft + 8 * dpi, vRight - wPhys - 8 * dpi));

        // 垂直：看板底边下方 + 间距；放不下翻到顶边上方
        double topPhys = ownerPhys.Bottom + GapPhys(dpi);
        if (topPhys + hPhys > vBottom - 8 * dpi)
        {
            topPhys = ownerPhys.Top - hPhys - GapPhys(dpi);
        }
        topPhys = Math.Clamp(topPhys, vTop + 8 * dpi, Math.Max(vTop + 8 * dpi, vBottom - hPhys - 8 * dpi));

        return (leftPhys / dpi, topPhys / dpi);
    }

    /// <summary>
    /// 让窗口居中停在 owner 所在的那块屏幕上（物理像素换算回 DIP）。
    /// </summary>
    public static (double LeftDip, double TopDip) CenterOn(Window owner, double widthDip, double heightDip)
    {
        var hwnd = new WindowInteropHelper(owner).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return (owner.Left, owner.Top);
        }

        double dpi = DpiOf(owner);
        GetWindowRect(hwnd, out var ownerPhys);
        var monitors = EnumerateMonitors();
        if (monitors.Count == 0)
        {
            return (owner.Left, owner.Top);
        }

        // 找 owner 中心点落在哪块屏，就在那块屏里居中
        double cx = (ownerPhys.Left + ownerPhys.Right) / 2.0;
        double cy = (ownerPhys.Top + ownerPhys.Bottom) / 2.0;
        Rect mon = monitors[0];
        foreach (var m in monitors)
        {
            if (cx >= m.Left && cx < m.Right && cy >= m.Top && cy < m.Bottom)
            {
                mon = m;
                break;
            }
        }

        double wPhys = widthDip * dpi;
        double hPhys = heightDip * dpi;
        double leftPhys = mon.Left + (mon.Width - wPhys) / 2;
        double topPhys = mon.Top + (mon.Height - hPhys) / 2;

        return (leftPhys / dpi, topPhys / dpi);
    }

    /// <summary>
    /// 诊断：把本进程所有可见窗口的物理像素矩形写到日志，验证多屏定位是否正确。
    /// </summary>
    public static void DumpWindows(string path)
    {
        try
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"[{DateTime.Now:HH:mm:ss}] === 窗口枚举 ===");
            EnumWindows((IntPtr h, IntPtr _) =>
            {
                GetWindowThreadProcessId(h, out uint pid);
                if (pid != Environment.ProcessId)
                {
                    return true;
                }

                if (!IsWindowVisible(h))
                {
                    return true;
                }

                GetWindowRect(h, out var r);
                var title = new System.Text.StringBuilder(256);
                GetWindowText(h, title, title.Capacity);
                sb.AppendLine($"  hwnd={h} title='{title}' rect=({r.Left},{r.Top},{r.Right},{r.Bottom}) w={r.Width} h={r.Height}");
                return true;
            }, IntPtr.Zero);

            System.IO.File.AppendAllText(path, sb.ToString());
        }
        catch
        {
            // 诊断失败不影响主流程
        }
    }

    /// <summary>抓整个虚拟桌面（所有屏幕拼起来）到 PNG，物理像素。</summary>
    public static void CaptureVirtualScreen(string path)
    {
        var monitors = EnumerateMonitors();
        int left = monitors.Min(m => m.Left);
        int top = monitors.Min(m => m.Top);
        int right = monitors.Max(m => m.Right);
        int bottom = monitors.Max(m => m.Bottom);
        int w = right - left;
        int h = bottom - top;

        using var bmp = new System.Drawing.Bitmap(w, h);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            g.CopyFromScreen(left, top, 0, 0, new System.Drawing.Size(w, h));
        }

        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    private static double GapPhys(double dpi) => 14 * dpi;

    private static double DpiOf(Window w)
    {
        var src = PresentationSource.FromVisual(w);
        return src?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
    }

    private static List<Rect> EnumerateMonitors()
    {
        var list = new List<Rect>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr m, IntPtr hdc, ref Rect r, IntPtr _) =>
        {
            list.Add(r);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    // ── P/Invoke ─────────────────────────────────────────────────

    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, ref Rect rect, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, System.Text.StringBuilder text, int maxCount);
}
