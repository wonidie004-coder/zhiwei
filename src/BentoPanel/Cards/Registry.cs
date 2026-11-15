using BentoPanel.Controls;

namespace BentoPanel.Cards;

/// <summary>
/// 卡片注册表。顺序 = 默认版面顺序；关掉一张，后面按"最矮列优先"自动补位。
/// B 段往里插硬件详情卡，D 段插内容卡，都不需要改版面代码。
/// </summary>
public static class Registry
{
    public static readonly CardDefinition[] All =
    [
        new()
        {
            Id = "clock", Title = "时钟", Cols = 2, Rows = 1, Icon = IconKind.Clock,
            Create = Views.Clock,
        },
        new()
        {
            Id = "cpu", Title = "CPU", Icon = IconKind.Cpu,
            Create = () => Views.Ring(IconKind.Cpu, "CPU", "DataBlueBrush", "TintBlueBrush",
                "DataBlueBrush", () => (Sampler.CpuPercent, $"{Environment.ProcessorCount} 线程")),
        },
        new()
        {
            Id = "memory", Title = "内存", Icon = IconKind.Mem,
            Create = () => Views.Ring(IconKind.Mem, "内存", "DataVioletBrush", "TintVioletBrush",
                "DataVioletBrush", () =>
                {
                    var (used, total, percent) = Services.Metrics.Memory();
                    return (percent, $"{used:F1} / {total:F1} GB");
                }),
        },
        new()
        {
            Id = "disk", Title = "存储", Icon = IconKind.Disk,
            Create = () => Views.Ring(IconKind.Disk, "存储", "DataWarmBrush", "TintWarmBrush",
                "DataWarmBrush", () =>
                {
                    var (free, total, _) = Services.Metrics.Disk();
                    double used = Math.Max(0, total - free);
                    double percent = total <= 0 ? 0 : used / total * 100;
                    return (percent, $"{Services.Metrics.FormatSize(free)} 可用");
                }),
        },
        new()
        {
            Id = "cpu.detail", Title = "CPU 详情", Cols = 2, Icon = IconKind.Cpu,
            Create = Views.CpuDetail,
        },
        new()
        {
            Id = "memory.detail", Title = "内存详情", Cols = 2, Icon = IconKind.Mem,
            Create = Views.MemoryDetail,
        },
        new()
        {
            Id = "os", Title = "版本", Icon = IconKind.Win,
            Create = Views.Os,
        },
        new()
        {
            Id = "uptime", Title = "开机时长", Icon = IconKind.Clock,
            Create = Views.Uptime,
        },
        new()
        {
            Id = "disk.detail", Title = "硬盘详情", Cols = 2, Rows = 2, Icon = IconKind.Disk,
            Create = Views.DiskDetail,
        },
        new()
        {
            Id = "network", Title = "网络", Icon = IconKind.Net,
            Create = Views.Network,
        },
        new()
        {
            Id = "wifi", Title = "Wi-Fi", Icon = IconKind.Wifi,
            Available = Services.Peripherals.HasWifi,
            Create = Views.Wifi,
        },
        new()
        {
            Id = "bt", Title = "蓝牙", Icon = IconKind.Bt,
            Available = Services.Peripherals.HasBluetooth,
            Create = Views.Bluetooth,
        },
        new()
        {
            Id = "brightness", Title = "亮度", Icon = IconKind.Sun,
            Create = Views.Brightness,
        },
        new()
        {
            Id = "volume", Title = "音量", Icon = IconKind.Speaker,
            Create = Views.VolumeCard,
        },
        new()
        {
            Id = "mic", Title = "麦克风", Icon = IconKind.Mic,
            Create = Views.Mic,
        },
        new()
        {
            Id = "gpu", Title = "显卡", Icon = IconKind.Display,
            Create = Views.Gpu,
        },
        new()
        {
            Id = "battery", Title = "电量", Icon = IconKind.Bat,
            Available = Services.Peripherals.HasBattery,
            Create = Views.Battery,
        },
        new()
        {
            Id = "os.detail", Title = "版本详情", Cols = 2, Icon = IconKind.Win,
            Create = Views.OsDetail,
        },
        new()
        {
            Id = "market", Title = "行情", Cols = 2, Icon = IconKind.Chart,
            Create = Views.Market,
        },
        new()
        {
            Id = "fx", Title = "汇率", Cols = 2, Icon = IconKind.Swap,
            Create = Views.Fx,
        },
        new()
        {
            Id = "weather", Title = "天气", Cols = 2, Icon = IconKind.Cloud,
            Create = Views.Weather,
        },
        new()
        {
            Id = "music", Title = "音乐", Cols = 3, Icon = IconKind.Music,
            Create = Views.Music,
        },
        new()
        {
            Id = "todo", Title = "待办", Cols = 3, Icon = IconKind.Check,
            Create = Views.Todo,
        },
    ];

    /// <summary>这台机器上真正存在的卡。没有电池/蓝牙的机器上，那两张卡直接不参与排版。</summary>
    public static CardDefinition[] Installed =>
        [.. All.Where(d => d.Available?.Invoke() ?? true)];

    public static CardDefinition? Find(string id) =>
        All.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.Ordinal));
}
