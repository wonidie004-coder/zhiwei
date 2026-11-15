using BentoPanel.Services;

namespace BentoPanel;

/// <summary>
/// 采样器收口：一个 1s 心跳里把所有硬件数据各取一次，所有卡片只读结果。
/// 之前 CPU 小卡和 CPU 详情卡各自调 CpuPercent()，同一 tick 里第二次差值为 0，
/// 详情卡永远显示 0% —— 收到这里以后就只有一个采样点。
/// </summary>
internal static class Sampler
{
    private static int _drivesTick;

    public static double CpuPercent { get; private set; }

    /// <summary>每逻辑核占用，长度 = 逻辑核数。</summary>
    public static double[] Cores { get; private set; } = [];

    public static MemoryDetail Memory { get; private set; }

    public static DriveSlice[] Drives { get; private set; } = [];

    public static double Ghz { get; private set; }

    /// <summary>分区信息 5 秒刷一次就够了，每秒枚举一遍太浪费。</summary>
    public static void Tick()
    {
        CpuPercent = Metrics.CpuPercent();
        Cores = Hardware.PerCore();
        Memory = Hardware.Memory();
        Ghz = Hardware.CpuGhz();
        Volume.Refresh();
        Mic.Refresh();

        if (_drivesTick++ % 5 == 0 || Drives.Length == 0)
        {
            Drives = Hardware.Drives();
        }
    }
}
