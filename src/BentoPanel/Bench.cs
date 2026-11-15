using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using BentoPanel.State;

namespace BentoPanel;

/// <summary>
/// 性能基线：把窗口开在屏幕外，跑 N 秒 1s 心跳，量进程自己花了多少 CPU。
/// 这是"空闲 CPU &lt; 0.8%"这条预算的唯一裁判。
/// </summary>
internal static class Bench
{
    internal static void Run(int seconds)
    {
        var state = new AppState();
        var window = new MainWindow(headless: true, state);
        window.Show();
        window.StartTickForTest();
        App.Pump();

        var process = Process.GetCurrentProcess();
        process.Refresh();
        var cpuBefore = process.TotalProcessorTime;
        var clock = Stopwatch.StartNew();

        var frame = new DispatcherFrame();
        var stop = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        stop.Tick += (_, _) =>
        {
            stop.Stop();
            frame.Continue = false;
        };
        stop.Start();
        Dispatcher.PushFrame(frame);

        clock.Stop();
        process.Refresh();
        var cpuAfter = process.TotalProcessorTime;

        double cpuMs = (cpuAfter - cpuBefore).TotalMilliseconds;
        double wallMs = clock.Elapsed.TotalMilliseconds;
        double percent = cpuMs / (wallMs * Environment.ProcessorCount) * 100;

        process.Refresh();
        double memoryMb = process.WorkingSet64 / 1024.0 / 1024;

        Console.WriteLine($"窗口      {window.Width:F0} × {window.Height:F0}，卡片 {window.CardsOnBoard.Count} 张");
        Console.WriteLine($"时长      {wallMs / 1000:F1} s，1s 心跳");
        Console.WriteLine($"CPU       {percent:F2} %（预算 0.8 %）");
        Console.WriteLine($"工作集    {memoryMb:F0} MB（预算 130 MB）");

        window.Close();
        Application.Current.Shutdown(percent <= 0.8 ? 0 : 2);
    }
}
