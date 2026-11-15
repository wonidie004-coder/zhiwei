using System.Diagnostics;
using Microsoft.Win32;

namespace BentoPanel;

/// <summary>
/// 开机自启：写 HKCU\...\Run。路径必须整体加引号，否则 "C:\Program Files\..." 会被拆成两段。
/// Win11 的任务管理器"禁用"不会删 Run 键，而是写 StartupApproved 标记，所以要两边都看。
/// </summary>
internal static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string Name = "知微";

    /// <summary>改名前的旧键名。启用/修复时顺手删掉，否则旧 exe 还会被拉起来，桌面上出两块面板。</summary>
    private const string LegacyName = "BentoPanel";

    /// <summary>当前可执行文件路径（单文件发布时就是 exe 本身）。</summary>
    private static string ExePath
    {
        get
        {
            var path = Environment.ProcessPath;
            if (string.IsNullOrEmpty(path))
            {
                path = Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
            }

            return path;
        }
    }

    private static string Command => $"\"{ExePath}\" --autostart";

    /// <summary>注册表里有这条，并且没有被任务管理器禁用。</summary>
    public static bool IsEnabled
    {
        get
        {
            try
            {
                using var run = Registry.CurrentUser.OpenSubKey(RunKey);
                var value = run?.GetValue(Name) as string;
                if (string.IsNullOrEmpty(value))
                {
                    return false;
                }

                using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
                if (approved?.GetValue(Name) is byte[] flags && flags.Length > 0)
                {
                    // 最低位是 1 表示"已禁用"
                    return (flags[0] & 1) == 0;
                }

                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    public static bool Enable()
    {
        try
        {
            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            run?.SetValue(Name, Command, RegistryValueKind.String);

            // 改名前的旧键删掉，避免新旧两份一起被拉起
            run?.DeleteValue(LegacyName, throwOnMissingValue: false);

            // 顺手清掉"已禁用"标记，否则写了 Run 也不会跑
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
            approved?.DeleteValue(Name, throwOnMissingValue: false);
            approved?.DeleteValue(LegacyName, throwOnMissingValue: false);

            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static bool Disable()
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            run?.DeleteValue(Name, throwOnMissingValue: false);
            run?.DeleteValue(LegacyName, throwOnMissingValue: false);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static bool Set(bool on) => on ? Enable() : Disable();

    /// <summary>exe 被挪了位置或改了名：Run 里指向旧路径/旧键名时自动改写。</summary>
    public static void RepairIfStale()
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (run is null)
            {
                return;
            }

            if (run.GetValue(Name) is not string value)
            {
                // 改名后第一次启动：旧键还在就搬到新键名下，别让用户手动设
                if (run.GetValue(LegacyName) is string)
                {
                    run.SetValue(Name, Command, RegistryValueKind.String);
                    run.DeleteValue(LegacyName, throwOnMissingValue: false);
                }

                return;
            }

            if (!string.Equals(value, Command, StringComparison.OrdinalIgnoreCase))
            {
                run.SetValue(Name, Command, RegistryValueKind.String);
            }
        }
        catch (Exception)
        {
            // 改不了就算了，不影响本次运行
        }
    }
}
