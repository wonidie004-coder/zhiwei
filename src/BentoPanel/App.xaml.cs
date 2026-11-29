using System.IO;
using System.Windows;
using System.Windows.Threading;
using BentoPanel.Controls;
using BentoPanel.Services;
using BentoPanel.State;

namespace BentoPanel;

public partial class App : Application
{
    private static Mutex? _instance;

    public static bool Headless { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            try
            {
                var log = Path.Combine(AppContext.BaseDirectory, "crash.log");
                File.AppendAllText(log, $"[{DateTime.Now:HH:mm:ss}] {args.Exception}{Environment.NewLine}{Environment.NewLine}");
            }
            catch (IOException)
            {
                // 日志都写不了就算了，别在异常处理里再抛
            }

            args.Handled = true;
        };

        Headless = e.Args.Contains("--selftest", StringComparer.OrdinalIgnoreCase);

        // 单实例：已经在跑就什么都不做。自检/探针/基准要能并行跑，跳过这把锁。
        bool toolMode = Headless
            || e.Args.Contains("--probe", StringComparer.OrdinalIgnoreCase)
            || e.Args.Contains("--bench", StringComparer.OrdinalIgnoreCase)
            || e.Args.Contains("--fly", StringComparer.OrdinalIgnoreCase)
            || e.Args.Contains("--flyvolume", StringComparer.OrdinalIgnoreCase)
            || e.Args.Contains("--menu", StringComparer.OrdinalIgnoreCase)
            || e.Args.Contains("--dock", StringComparer.OrdinalIgnoreCase)
            || e.Args.Contains("--weather", StringComparer.OrdinalIgnoreCase)
            || e.Args.Contains("--flyweather", StringComparer.OrdinalIgnoreCase)
            || e.Args.Contains("--weathercheck", StringComparer.OrdinalIgnoreCase);

        if (!toolMode)
        {
            _instance = new Mutex(true, @"Local\BentoPanel.SingleInstance", out bool isFirst);
            if (!isFirst)
            {
                Shutdown();
                return;
            }
        }

        if (e.Args.Contains("--weathercheck", StringComparer.OrdinalIgnoreCase))
        {
            var result = Task.Run(async () => await Services.WeatherService.FetchAsync()).GetAwaiter().GetResult();
            var log = Path.Combine(Path.GetTempPath(), "bentopanel-weather.log");
            File.AppendAllText(log, $"[{DateTime.Now:HH:mm:ss}] weathercheck result={(result is null ? "NULL(失败)" : $"{result.Temp:F1}° {result.Text} 天数={result.Days.Count}")}{Environment.NewLine}");
            Shutdown();
            return;
        }

        if (e.Args.Contains("--autostart", StringComparer.OrdinalIgnoreCase))
        {
            AutoStart.RepairIfStale();
        }

        if (e.Args.Contains("--probe", StringComparer.OrdinalIgnoreCase))
        {
            Probe.Run();
            Shutdown();
            return;
        }

        if (Arg(e.Args, "--bench") is string benchSeconds && int.TryParse(benchSeconds, out int secs))
        {
            Themes.Apply(Themes.All[0].Key);
            Bench.Run(Math.Clamp(secs, 3, 60));
            return;
        }

        if (Headless)
        {
            Themes.Apply(Themes.All[0].Key);
            SelfTest.Run(e.Args);
            return;
        }

        var state = Store.Load();

        // 先把存档里的城市装上，Feeds 第一次拉天气就按它来
        WeatherCityStore.Initialize(state);

        // 毛玻璃透明度的存档值先灌进去，再套主题（glass 主题的板底 alpha 由它决定）
        Themes.SetGlassOpacity(state.Opacity);
        Themes.Apply(state.Theme);

        Feeds.Start();
        Services.Media.Start();

        var window = new MainWindow(headless: false, state);
        MainWindow = window;
        window.Show();

        // --menu：把右键菜单弹出来，留给外面截图（Popup 是独立窗口，RenderTargetBitmap 截不到）
        if (e.Args.Contains("--menu", StringComparer.OrdinalIgnoreCase))
        {
            var open = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            open.Tick += (_, _) =>
            {
                open.Stop();
                window.OpenMenuForTest();
            };
            open.Start();

            var sub = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
            sub.Tick += (_, _) =>
            {
                sub.Stop();
                window.OpenSubmenuForTest();
            };
            sub.Start();

            var quit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
            quit.Tick += (_, _) =>
            {
                quit.Stop();
                Shutdown();
            };
            quit.Start();
        }

        // --fly：把亮度浮层弹出来 2 秒再退出，用来验证面板内浮层的落点与动效不会崩
        if (e.Args.Contains("--fly", StringComparer.OrdinalIgnoreCase))
        {
            var open = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            open.Tick += (_, _) =>
            {
                open.Stop();
                window.OpenBrightnessForTest();
            };
            open.Start();

            var shot = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1300) };
            shot.Tick += (_, _) =>
            {
                shot.Stop();
                try
                {
                    window.CaptureScreen(Path.Combine(AppContext.BaseDirectory, "flyout.png"));
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex.Message);
                }
            };
            shot.Start();

            var quit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
            quit.Tick += (_, _) =>
            {
                quit.Stop();
                Shutdown();
            };
            quit.Start();
        }

        // --flyvolume：物理屏打开音量浮层，把条设到极低值（3%）和静音，各自抓图，
        // 验证 Border 圆角胶囊在 DWM 合成下的真实形态——"自检绿真机丑"的雷区
        if (e.Args.Contains("--flyvolume", StringComparer.OrdinalIgnoreCase))
        {
            var phase = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            phase.Tick += (_, _) =>
            {
                phase.Stop();
                ShowVolumeShot(window, 3, muted: false, "flyvol-low.png");
            };
            phase.Start();

            var phase2 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1700) };
            phase2.Tick += (_, _) =>
            {
                phase2.Stop();
                ShowVolumeShot(window, 0, muted: true, "flyvol-mute.png");
            };
            phase2.Start();

            var quit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            quit.Tick += (_, _) =>
            {
                quit.Stop();
                Shutdown();
            };
            quit.Start();
        }

        // --theme <key>：物理屏切到指定主题并真实抓屏。透明主题的 alpha 只在
        // 真机 DWM 合成下才透出桌面，RTB 离屏会把透明区渲染成黑，看不到效果。
        if (Arg(e.Args, "--theme") is string themeKey)
        {
            var apply = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            apply.Tick += (_, _) =>
            {
                apply.Stop();
                window.SwitchTheme(themeKey);
            };
            apply.Start();

            var shot = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1100) };
            shot.Tick += (_, _) =>
            {
                shot.Stop();
                try
                {
                    window.CaptureScreen(Path.Combine(AppContext.BaseDirectory, $"theme-{themeKey}.png"));
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex.Message);
                }
            };
            shot.Start();

            var quit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            quit.Tick += (_, _) =>
            {
                quit.Stop();
                Shutdown();
            };
            quit.Start();
        }

        // --glassopacity <0.4~1.0>：物理屏切到毛玻璃、设指定透明度，真实抓屏，
        // 验证不同透明度下的通透效果差异。
        if (Arg(e.Args, "--glassopacity") is string opStr && double.TryParse(opStr, out double op))
        {
            var apply = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            apply.Tick += (_, _) =>
            {
                apply.Stop();
                window.SwitchTheme("glass");
                Themes.SetGlassOpacity(op);
            };
            apply.Start();

            var shot = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1100) };
            shot.Tick += (_, _) =>
            {
                shot.Stop();
                try
                {
                    window.CaptureScreen(Path.Combine(AppContext.BaseDirectory, $"glassop-{op:F2}.png"));
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex.Message);
                }
            };
            shot.Start();

            var quit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            quit.Tick += (_, _) =>
            {
                quit.Stop();
                Shutdown();
            };
            quit.Start();
        }

        // --dock：打开卡片管理 + 透明度两个独立窗口，枚举它们的物理像素位置 + 抓整个虚拟屏，
        // 用来验证多屏（副屏）下的停靠定位是否正确。
        if (e.Args.Contains("--dock", StringComparer.OrdinalIgnoreCase))
        {
            var open = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            open.Tick += (_, _) =>
            {
                open.Stop();
                window.OpenCardManagerForTest();
                window.OpenOpacityPanelForTest();
            };
            open.Start();

            var dump = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            dump.Tick += (_, _) =>
            {
                dump.Stop();
                ScreenDock.DumpWindows(Path.Combine(AppContext.BaseDirectory, "dock-diag.log"));
                try
                {
                    ScreenDock.CaptureVirtualScreen(Path.Combine(AppContext.BaseDirectory, "dock-full.png"));
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex.Message);
                }
            };
            dump.Start();

            var quit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
            quit.Tick += (_, _) =>
            {
                quit.Stop();
                Shutdown();
            };
            quit.Start();
        }

        // --flyopacity：物理屏切到毛玻璃主题、打开透明度浮层，真实抓屏，
        // 验证拖动滑块的 UI 与不同透明度下的通透效果。
        if (e.Args.Contains("--flyopacity", StringComparer.OrdinalIgnoreCase))
        {
            var apply = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            apply.Tick += (_, _) =>
            {
                apply.Stop();
                window.SwitchTheme("glass");
                window.OpenOpacityPanelForTest();
            };
            apply.Start();

            var shot = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
            shot.Tick += (_, _) =>
            {
                shot.Stop();
                try
                {
                    window.CaptureScreen(Path.Combine(AppContext.BaseDirectory, "flyopacity.png"));
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex.Message);
                }
            };
            shot.Start();

            var quit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
            quit.Tick += (_, _) =>
            {
                quit.Stop();
                Shutdown();
            };
            quit.Start();
        }

        // --flyweather：打开 16 天预报浮层，真实抓屏验证列表布局（温度数字/日期是否被裁切遮挡）
        if (e.Args.Contains("--flyweather", StringComparer.OrdinalIgnoreCase))
        {
            var open = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            open.Tick += (_, _) =>
            {
                open.Stop();
                window.OpenWeatherPanelForTest();
            };
            open.Start();

            var shot = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1400) };
            shot.Tick += (_, _) =>
            {
                shot.Stop();
                try
                {
                    window.CaptureScreen(Path.Combine(AppContext.BaseDirectory, "flyweather.png"));
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex.Message);
                }
            };
            shot.Start();

            var quit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
            quit.Tick += (_, _) =>
            {
                quit.Stop();
                Shutdown();
            };
            quit.Start();
        }

        // --weather：打开天气详情窗口（雨天样本），间隔截两张图验证雨丝动画在动
        if (e.Args.Contains("--weather", StringComparer.OrdinalIgnoreCase))
        {
            var open = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            open.Tick += (_, _) =>
            {
                open.Stop();
                window.OpenWeatherDetailForTest();
            };
            open.Start();

            var shot1 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1300) };
            shot1.Tick += (_, _) =>
            {
                shot1.Stop();
                try
                {
                    window.CaptureWeatherDetail(Path.Combine(AppContext.BaseDirectory, "weather-1.png"));
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex.Message);
                }
            };
            shot1.Start();

            var shot2 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1800) };
            shot2.Tick += (_, _) =>
            {
                shot2.Stop();
                try
                {
                    window.CaptureWeatherDetail(Path.Combine(AppContext.BaseDirectory, "weather-2.png"));
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex.Message);
                }
            };
            shot2.Start();

            var quit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            quit.Tick += (_, _) =>
            {
                quit.Stop();
                Shutdown();
            };
            quit.Start();
        }
    }

    private static void ShowVolumeShot(MainWindow window, double percent, bool muted, string fileName)
    {
        window.OpenVolumeForTest();
        window.UpdateLayout();

        // 果冻 + 淡入动画要跑完（~300ms），否则截到的浮层还在透明态
        var until = DateTime.UtcNow.AddMilliseconds(450);
        while (DateTime.UtcNow < until)
        {
            Pump();
            System.Threading.Thread.Sleep(12);
        }

        // 找到浮层里的 FlyoutBar，把它设到目标低值 / 静音态
        var bar = FindFlyoutBar(window.OverlayCanvasForTest);
        if (bar is not null)
        {
            bar.SetPercent(percent);
            bar.Muted = muted;
        }

        window.UpdateLayout();
        Pump();
        System.Threading.Thread.Sleep(60);

        try
        {
            // 用真实抓屏（DWM 合成），RTB 离屏渲染验证圆角不可信
            window.CaptureScreen(Path.Combine(AppContext.BaseDirectory, fileName));
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }
    }

    private static Controls.FlyoutBar? FindFlyoutBar(System.Windows.Controls.Canvas root)
    {
        foreach (var child in FindVisualChildren(root))
        {
            if (child is Controls.FlyoutBar bar)
            {
                return bar;
            }
        }

        return null;
    }

    private static IEnumerable<System.Windows.DependencyObject> FindVisualChildren(System.Windows.DependencyObject parent)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var grand in FindVisualChildren(child))
            {
                yield return grand;
            }
        }
    }

    private static string? Arg(string[] args, string name)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }

    internal static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(
            DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }
}
