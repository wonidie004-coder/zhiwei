using System.Runtime.InteropServices;
using Microsoft.Win32;
using Windows.Devices.Radios;
using Windows.Networking.Connectivity;

namespace BentoPanel.Services;

/// <summary>WiFi 当前连接。</summary>
public sealed record WifiState(string Ssid, int SignalBars, bool Connected);

/// <summary>蓝牙适配器状态。</summary>
public sealed record BtState(bool Present, bool On, string Name);

/// <summary>显卡。</summary>
public sealed record GpuInfo(string Name, double MemoryGb);

/// <summary>电池。台式机没有电池，卡片就不该出现。</summary>
public sealed record BatteryState(bool Present, int Percent, bool Charging, int MinutesLeft);

/// <summary>
/// 四张"有没有看机器"的卡：WiFi / 蓝牙 / 显卡 / 电池。
/// 每张都先判断自己该不该存在，不存在就从菜单和版面里消失。
/// </summary>
public static class Peripherals
{
    // ── WiFi（WinRT，不用写 WlanAPI 那一套）─────────────────────
    public static WifiState Wifi()
    {
        try
        {
            var profile = NetworkInformation.GetInternetConnectionProfile();
            if (profile is null)
            {
                return new WifiState("未连接", 0, false);
            }

            if (profile.IsWlanConnectionProfile && profile.WlanConnectionProfileDetails is { } wlan)
            {
                var ssid = wlan.GetConnectedSsid() ?? "Wi-Fi";
                return new WifiState(ssid, profile.GetSignalBars() ?? 0, true);
            }

            // 有线连接：也归到这张卡里，显示网卡类型
            return new WifiState("有线网络", 5, true);
        }
        catch (Exception)
        {
            return new WifiState("未连接", 0, false);
        }
    }

    public static bool HasWifi()
    {
        try
        {
            var profile = NetworkInformation.GetInternetConnectionProfile();
            return profile is not null;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // ── 蓝牙 ────────────────────────────────────────────────────
    private static BtState _bt = new(false, false, string.Empty);
    private static DateTime _btAt = DateTime.MinValue;

    public static BtState Bluetooth()
    {
        if ((DateTime.UtcNow - _btAt).TotalSeconds < 30)
        {
            return _bt;
        }

        _btAt = DateTime.UtcNow;
        _ = RefreshBluetoothAsync();
        return _bt;
    }

    private static async Task RefreshBluetoothAsync()
    {
        try
        {
            var radios = await Radio.GetRadiosAsync();
            var bt = radios.FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);

            _bt = bt is null
                ? new BtState(false, false, string.Empty)
                : new BtState(true, bt.State == RadioState.On, bt.Name);
        }
        catch (Exception)
        {
            _bt = new BtState(false, false, string.Empty);
        }
    }

    public static bool HasBluetooth() => Bluetooth().Present;

    // ── 显卡 ────────────────────────────────────────────────────
    private static GpuInfo? _gpu;

    public static GpuInfo Gpu()
    {
        if (_gpu is not null)
        {
            return _gpu;
        }

        try
        {
            // 枚举所有显示适配器，跳过虚拟显卡（远控/虚拟显示/远程桌面/微软基础显示），
            // 只保留真实显卡（NVIDIA / AMD / Intel），避免读到 OrayIddDriver 这类虚拟驱动。
            // 优先级：NVIDIA > AMD > Intel > 其他。
            string? nvidia = null, amd = null, intel = null, fallback = null;
            var keyByDesc = new Dictionary<string, string>();

            using var classKey = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (classKey is not null)
            {
                foreach (var subName in classKey.GetSubKeyNames())
                {
                    // 只处理 0000 / 0001 / ... 这类数字子键，跳过 Properties 等
                    if (!subName.All(char.IsDigit))
                    {
                        continue;
                    }

                    using var key = classKey.OpenSubKey(subName);
                    string? desc = key?.GetValue("DriverDesc")?.ToString()?.Trim();
                    if (string.IsNullOrEmpty(desc))
                    {
                        continue;
                    }

                    // 虚拟显卡黑名单：向日葵/远控、虚拟显示、远程桌面、微软基础显示、Hyper-V 等
                    bool isVirtual = desc.Contains("OrayIdd", StringComparison.OrdinalIgnoreCase)
                        || desc.Contains("IddDriver", StringComparison.OrdinalIgnoreCase)
                        || desc.Contains("Virtual Display", StringComparison.OrdinalIgnoreCase)
                        || desc.Contains("Virtual Monitor", StringComparison.OrdinalIgnoreCase)
                        || desc.Contains("Remote Display", StringComparison.OrdinalIgnoreCase)
                        || desc.Contains("Microsoft Basic Display", StringComparison.OrdinalIgnoreCase)
                        || desc.Contains("Microsoft Basic Render", StringComparison.OrdinalIgnoreCase)
                        || desc.Contains("Microsoft Hyper-V", StringComparison.OrdinalIgnoreCase)
                        || desc.Contains("RDP", StringComparison.OrdinalIgnoreCase)
                        || desc.Contains("Indirect Display", StringComparison.OrdinalIgnoreCase)
                        || desc.Contains("Sunlogin", StringComparison.OrdinalIgnoreCase)
                        || desc.Contains("Parsec", StringComparison.OrdinalIgnoreCase)
                        || desc.Contains("Spacedesk", StringComparison.OrdinalIgnoreCase);

                    if (isVirtual)
                    {
                        continue;
                    }

                    keyByDesc[desc] = subName;

                    if (desc.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)
                        || desc.Contains("GeForce", StringComparison.OrdinalIgnoreCase))
                    {
                        nvidia ??= desc;
                    }
                    else if (desc.Contains("Radeon", StringComparison.OrdinalIgnoreCase)
                        || desc.Contains("AMD", StringComparison.OrdinalIgnoreCase))
                    {
                        amd ??= desc;
                    }
                    else if (desc.Contains("Intel", StringComparison.OrdinalIgnoreCase)
                        || desc.Contains("Iris", StringComparison.OrdinalIgnoreCase)
                        || desc.Contains("UHD", StringComparison.OrdinalIgnoreCase)
                        || desc.Contains("HD Graphics", StringComparison.OrdinalIgnoreCase))
                    {
                        intel ??= desc;
                    }
                    else
                    {
                        fallback ??= desc;
                    }
                }
            }

            // 按优先级选显卡
            string? name = nvidia ?? amd ?? intel ?? fallback;
            string? firstRealKey = name is null ? null : keyByDesc.GetValueOrDefault(name);

            // 从选中的显卡子键读显存
            double memory = 0;
            if (firstRealKey is not null)
            {
                using var selKey = classKey?.OpenSubKey(firstRealKey);
                if (selKey?.GetValue("HardwareInformation.qwMemorySize") is long bytes && bytes > 0)
                {
                    memory = bytes / 1024.0 / 1024 / 1024;
                }
                else if (selKey?.GetValue("HardwareInformation.MemorySize") is int bytes32 && bytes32 > 0)
                {
                    memory = bytes32 / 1024.0 / 1024 / 1024;
                }
            }

            if (string.IsNullOrEmpty(name))
            {
                name = "显卡";
            }

            _gpu = new GpuInfo(name, memory);
            return _gpu;
        }
        catch (Exception)
        {
            _gpu = new GpuInfo("显卡", 0);
            return _gpu;
        }
    }

    // ── 电池 ────────────────────────────────────────────────────
    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte AclLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out PowerStatus status);

    public static BatteryState Battery()
    {
        try
        {
            if (!GetSystemPowerStatus(out var status))
            {
                return new BatteryState(false, 0, false, 0);
            }

            // BatteryFlag 的 128 位表示"没有系统电池"，台式机就是这种
            bool present = (status.BatteryFlag & 0x80) == 0 && status.BatteryFlag != 255;
            if (!present)
            {
                return new BatteryState(false, 0, false, 0);
            }

            bool charging = (status.BatteryFlag & 0x08) != 0 || status.AclLineStatus == 1;
            int percent = status.BatteryLifePercent > 100 ? 0 : status.BatteryLifePercent;

            return new BatteryState(true, percent, charging, status.BatteryLifeTime);
        }
        catch (Exception)
        {
            return new BatteryState(false, 0, false, 0);
        }
    }

    public static bool HasBattery() => Battery().Present;
}
