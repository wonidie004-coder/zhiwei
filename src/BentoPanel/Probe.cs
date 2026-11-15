using BentoPanel.Services;

namespace BentoPanel;

/// <summary>
/// `--probe`：把 B 段的硬件读数打两遍（间隔 1 秒），用来核对每核占用和主频是不是真的在动。
/// 只读、不建窗口，排查数据问题时用。
/// </summary>
internal static class Probe
{
    internal static void Run()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        Console.WriteLine($"型号   {Hardware.CpuModel}");
        Console.WriteLine($"核数   {Hardware.PhysicalCores} 核 / {Hardware.LogicalCores} 线程");

        var mem = Hardware.Memory();
        Console.WriteLine($"内存   {mem.UsedGb:F1} / {mem.TotalGb:F1} GB（{mem.Percent:F0}%）");
        Console.WriteLine($"提交   {mem.CommitUsedGb:F1} / {mem.CommitLimitGb:F1} GB，分页 {mem.PagefileGb:F1} GB");

        foreach (var d in Hardware.Drives())
        {
            Console.WriteLine($"分区   {d.Letter} {d.Label}  {d.UsedGb:F1} / {d.TotalGb:F1} GB（{d.Percent:F0}%）");
        }

        var os = Hardware.OsDetail();
        Console.WriteLine($"版本   {os.Product} {os.Edition} {os.DisplayVersion} {os.Build}，装于 {os.Installed:yyyy-MM-dd}");

        foreach (var d in Displays.All)
        {
            Console.WriteLine($"屏幕   {d.Device} {d.Name} {(d.SupportsBrightness ? $"{d.Percent}%（0-{d.MaxBrightness}）" : "不支持亮度")}");
        }

        // --bri：把当前值原样写回去一次，验证 SetVCPFeature 通路（不改可见亮度）
        if (Environment.GetCommandLineArgs().Contains("--bri", StringComparer.OrdinalIgnoreCase))
        {
            foreach (var d in Displays.Dimmable)
            {
                int before = d.Percent;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                bool ok = Displays.SetBrightness(d, before);
                sw.Stop();
                int after = Displays.ReadBrightness(d);
                Console.WriteLine($"写入   {d.ShortLabel} {before}% → {after}%  成功={ok}  耗时 {sw.ElapsedMilliseconds}ms");
            }
        }

        for (int round = 1; round <= 2; round++)
        {
            var cores = Hardware.PerCore();
            var raw = Hardware.DebugPower();
            Console.WriteLine($"主频   {Hardware.CpuGhz():F2} GHz   原始 {raw.Mhz:F2} GHz，status={raw.Status}   （第 {round} 次）");
            Console.WriteLine($"每核   {string.Join(" ", cores.Select(c => ((int)Math.Round(c)).ToString("00")))}");
            Thread.Sleep(1000);
        }
    }
}
