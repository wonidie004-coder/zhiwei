using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using BentoPanel.Board;
using BentoPanel.Cards;
using BentoPanel.Services;
using BentoPanel.State;

namespace BentoPanel;

/// <summary>
/// 离屏自检：窗口开在屏幕外，全程不动鼠标、不抢焦点。
/// 断言两件事——版面没有重叠、没有空洞；顺带把 10 套主题各渲染一张 PNG 看真实效果。
/// </summary>
internal static class SelfTest
{
    private static readonly List<(string Name, bool Pass, string Detail)> Results = [];
    private static string _outDir = "selftest-out";

    internal static void Run(string[] args)
    {
        _outDir = Arg(args, "--out") ?? Path.Combine(AppContext.BaseDirectory, "selftest-out");
        Directory.CreateDirectory(_outDir);

        // 自检不读用户存档，永远跑一份"全部卡片打开"的干净状态
        var state = new AppState();
        var window = new MainWindow(headless: true, state);
        window.Show();
        App.Pump();

        // 离线也要有内容可看：汇率/天气先塞固定样本
        Feeds.SeedSample();
        Services.TodoStore.SetDemoForTest(
            ("接 DDC 亮度实测", true),
            ("把每核占用接进采样器", true),
            ("整理图标库到 21 个", false));

        // CPU 占用要两次采样才有差值：等 1 秒再刷一次，截图里才不是 0%
        Thread.Sleep(1050);
        window.UpdateCardsForTest();

        TestPackMockup();
        TestHardware();
        TestAudioVisual();
        TestLiveLayout(window);
        TestOverlay(window);

        foreach (var palette in Themes.All)
        {
            window.ApplyThemeForTest(palette.Key);
            App.Pump();
            window.Capture(Path.Combine(_outDir, $"theme-{palette.Key}.png"));
        }

        window.ApplyThemeForTest(Themes.All[0].Key);
        CaptureFlyouts(_outDir);
        TestFlyoutBars();
        TestReflow(window);
        TestEditMode(window);
        TestReorder(window);
        TestCompact(window);
        TestTodoAndCity(window);

        var text = Report();
        File.WriteAllText(Path.Combine(_outDir, "selftest.txt"), text, Encoding.UTF8);
        Console.WriteLine(text);

        window.Close();
        Application.Current.Shutdown(Results.Any(r => !r.Pass) ? 1 : 0);
    }

    // ── 1. 设计稿那 21 张卡的版面，必须严丝合缝铺满 6×6 ───────────
    private static void TestPackMockup()
    {
        (string Id, int Cols, int Rows)[] spec =
        [
            ("clock", 2, 1), ("cpu", 1, 1), ("memory", 1, 1), ("disk", 1, 1), ("battery", 1, 1),
            ("cpu.detail", 2, 1), ("memory.detail", 2, 1), ("os", 1, 1), ("uptime", 1, 1),
            ("disk.detail", 2, 2), ("network", 1, 1), ("wifi", 1, 1), ("bt", 1, 1), ("brightness", 1, 1),
            ("volume", 1, 1), ("gpu", 1, 1), ("os.detail", 2, 1),
            ("fx", 2, 1), ("weather", 2, 1),
            ("music", 3, 1), ("todo", 3, 1),
        ];

        var defs = spec.Select(s => new CardDefinition
        {
            Id = s.Id,
            Title = s.Id,
            Cols = s.Cols,
            Rows = s.Rows,
            Create = () => new CardInstance { View = new Border() },
        }).ToArray();

        var (placements, rows) = Layout.Pack(defs);

        var grid = new int[rows, Layout.Cols];
        int overlaps = 0;
        foreach (var p in placements)
        {
            for (int r = p.Row; r < p.Row + p.Rows; r++)
            {
                for (int c = p.Col; c < p.Col + p.Cols; c++)
                {
                    if (grid[r, c]++ > 0)
                    {
                        overlaps++;
                    }
                }
            }
        }

        int holes = 0;
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < Layout.Cols; c++)
            {
                if (grid[r, c] == 0)
                {
                    holes++;
                }
            }
        }

        Add("版面·无重叠", overlaps == 0, $"{spec.Length} 张卡，冲突格 {overlaps} 个");
        Add("版面·无空洞", holes <= 2, $"空洞 {holes} 格（删掉行情卡后，设计稿 6×6 天然少 2 格）");
        Add("版面·行数", rows == 6, $"排到 {rows} 行（设计稿 6 行）");
    }

    // ── 2. 硬件读数：B 段的四张详情卡全靠这些值 ─────────────────
    private static void TestHardware()
    {
        var model = Services.Hardware.CpuModel;
        Add("硬件·CPU 型号", !string.IsNullOrWhiteSpace(model) && model != "未知处理器", model);

        int physical = Services.Hardware.PhysicalCores;
        int logical = Services.Hardware.LogicalCores;
        Add("硬件·核数合理", physical > 0 && physical <= logical, $"{physical} 核 / {logical} 线程");

        var cores = Services.Hardware.PerCore();
        Add("硬件·每核条数", cores.Length == logical, $"{cores.Length} 条");

        double ghz = Services.Hardware.CpuGhz();
        Add("硬件·主频", ghz > 0.5 && ghz < 8, $"{ghz:F2} GHz");

        var mem = Services.Hardware.Memory();
        double diff = Math.Abs(mem.UsedGb + mem.AvailGb - mem.TotalGb);
        Add("硬件·内存自洽", diff < 0.05 && mem.TotalGb > 1,
            $"{mem.UsedGb:F1}+{mem.AvailGb:F1}={mem.TotalGb:F1} GB，偏差 {diff:F3}");

        var drives = Services.Hardware.Drives();
        bool drivesOk = drives.Length > 0 && drives.All(d => d.TotalGb > 1 && d.UsedGb >= 0 && d.UsedGb <= d.TotalGb + 0.1);
        Add("硬件·分区", drivesOk, drives.Length == 0 ? "一个都没读到" : string.Join("，", drives.Select(d => $"{d.Letter} {d.Percent:F0}%")));

        var os = Services.Hardware.OsDetail();
        Add("硬件·版本", os.Build.Length > 3 && os.DisplayVersion != "—", $"{os.Product} {os.Edition} {os.DisplayVersion} {os.Build}，装于 {os.Installed:yyyy-MM-dd}");
    }

    // ── 3. 亮度 + 音量：两块屏都要读得到，先不动硬件 ─────────────
    private static void TestAudioVisual()
    {
        var screens = Services.Displays.All;
        var dimmable = Services.Displays.Dimmable;

        Add("显示·枚举", screens.Count > 0,
            screens.Count == 0 ? "一台都没读到" : string.Join("，", screens.Select(s => $"{s.Device.Replace(@"\\.\", "")} {s.Name}")));

        Add("显示·可调亮度", dimmable.Count > 0,
            dimmable.Count == 0 ? "没有屏响应 VCP 0x10" : string.Join("，", dimmable.Select(d => $"{d.ShortLabel} {d.Percent}%")));

        bool sane = dimmable.All(d => d.Percent is >= 0 and <= 100 && d.MaxBrightness > 0);
        Add("显示·读数合理", sane, dimmable.Count == 0 ? "无" : $"最大值 {string.Join("/", dimmable.Select(d => d.MaxBrightness))}");

        Services.Volume.Refresh();
        Add("音量·默认设备", Services.Volume.Available, $"{(Services.Volume.Available ? $"{Services.Volume.Percent}%" : "没找到")}{(Services.Volume.Muted ? " · 已静音" : string.Empty)}");
    }

    /// <summary>把亮度、音量两块浮层离屏渲染成 PNG：开真窗口会闪一下，自检里直接画到图上。</summary>
    private static void CaptureFlyouts(string outDir, double scale = 2)
    {
        CaptureOne(Path.Combine(outDir, "flyout-brightness.png"), Controls.Flyouts.BrightnessPanel(), Controls.Flyouts.Width, scale);
        CaptureOne(Path.Combine(outDir, "flyout-volume.png"), Controls.Flyouts.VolumePanel(), Controls.Flyouts.Width, scale);
        CaptureOne(Path.Combine(outDir, "flyout-mic.png"), Controls.Flyouts.MicPanel(), Controls.Flyouts.Width, scale);
        CaptureOne(Path.Combine(outDir, "flyout-opacity.png"), Controls.Flyouts.OpacityPanel(_ => { }), Controls.Flyouts.Width, scale);
        CaptureOne(Path.Combine(outDir, "flyout-weather.png"), Controls.Flyouts.WeatherPanel(), Controls.Flyouts.Width, scale);
        CaptureOne(Path.Combine(outDir, "card-manager.png"),
            Controls.CardManager.Build(_ => true, _ => { }), Controls.CardManager.Width, scale);
    }

    private static void CaptureOne(string path, FrameworkElement content, double width, double scale)
    {
        var shell = new Border
        {
            Background = (System.Windows.Media.Brush)Application.Current.Resources["SunkenBrush"],
            CornerRadius = new CornerRadius(20),
            BorderThickness = new Thickness(1),
            BorderBrush = (System.Windows.Media.Brush)Application.Current.Resources["CardBorderBrush"],
            Padding = new Thickness(16, 14, 16, 15),
            Child = content,
        };

        shell.Measure(new Size(width, double.PositiveInfinity));
        shell.Arrange(new Rect(0, 0, width, shell.DesiredSize.Height));
        shell.UpdateLayout();
        App.Pump();

        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
            (int)Math.Round(width * scale),
            (int)Math.Round(shell.DesiredSize.Height * scale),
            96 * scale, 96 * scale,
            System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(shell);

        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));

        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    // ── 3.5 浮层与菜单 ──────────────────────────────────────────
    private static void TestOverlay(MainWindow window)
    {
        Add("菜单·主项数", window.MenuEntryCountForTest == 8, $"{window.MenuEntryCountForTest} 项");
        Add("菜单·主题项数", window.ThemeEntryCountForTest == Themes.All.Length,
            $"{window.ThemeEntryCountForTest} / {Themes.All.Length}");
        Add("卡片管理·行数", Controls.CardManager.RowCount == Registry.Installed.Length,
            $"{Controls.CardManager.RowCount} / {Registry.Installed.Length}");

        bool opened = window.OpenBrightnessForTest();
        window.UpdateLayout();
        App.Pump();

        var bounds = window.OverlayBounds;
        Add("浮层·亮度能开", opened && window.OverlayOpen && !bounds.IsEmpty,
            bounds.IsEmpty ? "没开出来" : $"{bounds.Width:F0}×{bounds.Height:F0}");
        Add("浮层·锚在亮度卡", window.OverlayAnchorForTest == "brightness", window.OverlayAnchorForTest ?? "null");

        // 落点必须整个在面板里：以前独立窗口那版就是从这儿开始跑偏的
        bool inside = bounds.Left >= 0 && bounds.Top >= 0
            && bounds.Right <= window.Width + 0.5 && bounds.Bottom <= window.Height + 0.5;
        Add("浮层·不出面板", inside,
            $"({bounds.Left:F0},{bounds.Top:F0}) → ({bounds.Right:F0},{bounds.Bottom:F0}) 面板 {window.Width:F0}×{window.Height:F0}");

        window.OpenVolumeForTest();
        window.UpdateLayout();
        App.Pump();

        Add("浮层·切到音量不串", window.OverlayAnchorForTest == "volume", window.OverlayAnchorForTest ?? "null");

        // 回归：浮层开着时窗口拖动必须被禁。以前没这条守卫，按住横条会触发
        // DragMove 模态循环，吞掉 MouseMove/Up，亮度音量就永远写不进硬件
        Add("浮层·开时不拖窗口", !window.WindowDragEnabledForTest, "IsOpen → 拖动禁用");

        // 果冻动画的终值必须是 1.0：停在 1.06 会一直显得胀
        double final = window.OverlayScaleAfterAnimation();
        Add("浮层·果冻终值 1.0", Math.Abs(final - 1.0) < 0.01, $"scale {final:F3}");
        Add("浮层·亮度是果冻", window.OverlayMotionForTest == "jelly", window.OverlayMotionForTest);

        // 代办走"从底部升到中间"：终态必须落在面板正中，且用的是位移动画
        bool rise = window.OpenRiseForTest();
        window.UpdateLayout();
        App.Pump();

        var box = window.OverlayBounds;
        double cx = box.Left + box.Width / 2;
        double cy = box.Top + box.Height / 2;

        Add("浮层·代办从下升起", rise && window.OverlayMotionForTest == "rise", window.OverlayMotionForTest);
        Add("浮层·代办落到正中",
            Math.Abs(cx - window.Width / 2) < 2 && Math.Abs(cy - window.Height / 2) < 2,
            $"中心 ({cx:F0},{cy:F0}) 面板 ({window.Width / 2:F0},{window.Height / 2:F0})");

        window.OverlayScaleAfterAnimation(); // 等回弹跑完再拍
        window.Capture(Path.Combine(_outDir, "overlay-rise.png"));

        // 收掉，别让它出现在后面的版面截图里
        window.CloseOverlayForTest();
        App.Pump();
    }

    // ── 3b. 浮层横条交互：离屏走同一条按下/拖动/抬起路径 ─────────
    private static void TestFlyoutBars()
    {
        // 亮度条：JumpOnClick = true，点哪跳哪，拖完 Commit
        var bright = new Controls.FlyoutBar();
        bright.Measure(new Size(268, 52));
        bright.Arrange(new Rect(0, 0, 268, 52));
        bright.UpdateLayout();
        bright.SetPercent(20);

        double scrubbed = -1, committed = -1;
        int taps = 0;
        bright.Scrub += v => scrubbed = v;
        bright.Commit += v => committed = v;
        bright.Tap += () => taps++;

        bright.Press(134); // 宽 268 → 中点 = 50%
        Add("横条·按下即跳", Math.Abs(bright.Percent - 50) < 1.5, $"按中点 → {bright.Percent:F1}%");

        bright.Move(214);  // 80%
        bright.Release();
        Add("横条·拖动跟手", Math.Abs(bright.Percent - 80) < 1.5, $"拖到 80% → {bright.Percent:F1}%");
        Add("横条·松手提交", Math.Abs(committed - 80) < 1.5, $"Commit {committed:F1}%");
        Add("横条·拖动不是点按", taps == 0, $"Tap 触发 {taps} 次");

        // 音量条：JumpOnClick = false，点一下 = 静音开关，音量值不动
        var vol = new Controls.FlyoutBar { JumpOnClick = false };
        vol.Measure(new Size(268, 52));
        vol.Arrange(new Rect(0, 0, 268, 52));
        vol.UpdateLayout();
        vol.SetPercent(30);

        double volCommit = -1;
        int volTaps = 0;
        vol.Commit += v => volCommit = v;
        vol.Tap += () => volTaps++;

        vol.Press(134);
        vol.Release();
        Add("横条·音量点按不跳值", Math.Abs(vol.Percent - 30) < 0.5, $"点中点后仍 {vol.Percent:F1}%");
        Add("横条·音量点按触发静音", volTaps == 1, $"Tap {volTaps} 次");
        Add("横条·音量点按也提交", Math.Abs(volCommit - 30) < 0.5, $"Commit {volCommit:F1}%");

        // 极小值：以前 WPF 把圆角夹成竖椭圆的雷区，现在是正圆头
        var tiny = new Controls.FlyoutBar();
        tiny.Measure(new Size(268, 52));
        tiny.Arrange(new Rect(0, 0, 268, 52));
        tiny.UpdateLayout();
        tiny.Press(3);
        tiny.Release();
        Add("横条·极小值不越界", tiny.Percent is > 0 and < 4, $"3px → {tiny.Percent:F2}%");

        // 透明度：拖动要实时改 GlassOpacity，且被夹在 0.4~1.0 之间
        double before = Themes.GlassOpacity;
        Themes.SetGlassOpacity(0.9);
        Add("透明度·夹在 0.4~1.0", Themes.GlassOpacity is >= 0.4 and <= 1.0,
            $"设 0.9 → {Themes.GlassOpacity:F2}");

        Themes.SetGlassOpacity(0.1);
        Add("透明度·下限 0.4", Math.Abs(Themes.GlassOpacity - 0.4) < 0.001,
            $"设 0.1 → 夹到 {Themes.GlassOpacity:F2}");

        Themes.SetGlassOpacity(2.0);
        Add("透明度·上限 1.0", Math.Abs(Themes.GlassOpacity - 1.0) < 0.001,
            $"设 2.0 → 夹到 {Themes.GlassOpacity:F2}");

        Themes.SetGlassOpacity(before);
    }

    // ── 4. 真实窗口：卡片互不重叠，且都在板内 ────────────────────
    private static void TestLiveLayout(MainWindow window)
    {
        var boxes = window.CardsOnBoard
            .Select(v => new Rect(Canvas.GetLeft(v), Canvas.GetTop(v), v.Width, v.Height))
            .ToArray();

        int overlaps = 0;
        for (int i = 0; i < boxes.Length; i++)
        {
            for (int j = i + 1; j < boxes.Length; j++)
            {
                var a = boxes[i];
                var b = boxes[j];
                a.Intersect(b);
                if (a.Width > 0.5 && a.Height > 0.5)
                {
                    overlaps++;
                }
            }
        }

        double right = boxes.Length == 0 ? 0 : boxes.Max(b => b.Right);
        double bottom = boxes.Length == 0 ? 0 : boxes.Max(b => b.Bottom);

        Add("实机·卡片数", boxes.Length == Registry.Installed.Length, $"{boxes.Length} / {Registry.Installed.Length}");
        Add("实机·无重叠", overlaps == 0, $"重叠 {overlaps} 对");
        Add("实机·不出界", right <= Layout.PanelWidth - Layout.Padding + 0.5 && bottom <= window.Height - Layout.Padding + 0.5,
            $"右缘 {right:F1} / 下缘 {bottom:F1}，窗口高 {window.Height:F0}");
    }

    // ── 5. 关掉几张卡：版面重排、不变高、仍然不重叠 ─────────────
    private static void TestReflow(MainWindow window)
    {
        double before = window.Height;
        string[] first = ["os", "uptime", "network"];

        foreach (var id in first)
        {
            window.ToggleCard(id);
        }

        App.Pump();

        var boxes = Boxes(window);
        Add("回填·少 3 张", boxes.Length == Registry.Installed.Length - 3, $"剩 {boxes.Length} 张");
        Add("回填·不变高", window.Height <= before + 0.5, $"{before:F0} → {window.Height:F0}");
        Add("回填·仍不重叠", Overlaps(boxes) == 0, $"重叠 {Overlaps(boxes)} 对");

        // 再关掉一半，窗口必须真的矮下来
        double mid = window.Height;
        string[] second = ["cpu.detail", "memory.detail", "disk.detail", "fx", "weather", "music", "todo", "clock"];

        foreach (var id in second)
        {
            window.ToggleCard(id);
        }

        App.Pump();

        Add("回填·关 12 张变矮", window.Height < mid - 1, $"{mid:F0} → {window.Height:F0}");
        Add("回填·12 张不重叠", Overlaps(Boxes(window)) == 0, $"剩 {Boxes(window).Length} 张");

        // 全部打开回去，版面和高度要能恢复原样
        foreach (var id in second.Concat(first))
        {
            window.ToggleCard(id);
        }

        App.Pump();

        var restored = Boxes(window);
        Add("回填·恢复原样",
            Math.Abs(window.Height - before) < 0.5 && restored.Length == Registry.Installed.Length,
            $"高度 {window.Height:F0}（原 {before:F0}），卡片 {restored.Length} 张");
    }

    // ── 6. 编辑模式：每张卡一个虚线框，退出后清干净 ──────────────
    private static void TestEditMode(MainWindow window)
    {
        int cards = window.CardsOnBoard.Count;

        window.SetEditing(true);
        App.Pump();

        Add("编辑·进得去", window.Editing, window.Editing ? "已进入编辑模式" : "没进去");
        Add("编辑·虚线框对得上", window.EditFrameCount == cards, $"{window.EditFrameCount} 个框 / {cards} 张卡");

        window.Capture(Path.Combine(_outDir, "edit-mode.png"));

        window.SetEditing(false);
        App.Pump();

        Add("编辑·退出清层", window.EditFrameCount == 0 && !window.Editing, $"剩 {window.EditFrameCount} 个框");
    }

    // ── 7. 拖拽：能拖到任意列、版面不乱、还能拖回去 ──────────────
    private static void TestReorder(MainWindow window)
    {
        var origin = window.CellOfForTest("clock");

        // 关键回归：以前只能在同一列里换顺序，往右拖会弹回原处。
        // 这里走真实拖拽那条路（格子换算 → Reorder → 重排），只是不灌鼠标事件。
        bool moved = window.DragToCellForTest("clock", 4, 0);
        App.Pump();

        var now = window.CellOfForTest("clock");
        Add("排序·拖到右列", moved && now.Col == 4, $"第 {origin.Col + 1} 列 → 第 {now.Col + 1} 列");
        Add("排序·版面不乱", Overlaps(Boxes(window)) == 0, $"重叠 {Overlaps(Boxes(window))} 对");
        Add("排序·卡片没丢", window.CardsOnBoard.Count == Registry.Installed.Length,
            $"{window.CardsOnBoard.Count} / {Registry.Installed.Length}");

        window.Capture(Path.Combine(_outDir, "order-after.png"));

        window.DragToCellForTest("clock", 0, 0);
        App.Pump();

        var back = window.CellOfForTest("clock");
        Add("排序·拖得回去", back.Col == 0, $"回到第 {back.Col + 1} 列第 {back.Row + 1} 行");

        // 后面的回填测试要跑纯自动布局，这里把钉子清掉
        window.ClearPinsForTest();
        App.Pump();
    }

    // ── 8. 紧凑模式：整块变矮、卡片不挤坏，切回来尺寸复原 ────────
    private static void TestCompact(MainWindow window)
    {
        double normal = window.Height;

        window.SetCompact(true);
        App.Pump();

        double compact = window.Height;
        Add("紧凑·整块变矮", compact < normal - 8, $"{normal:F0} → {compact:F0}");
        Add("紧凑·不重叠", Overlaps(Boxes(window)) == 0, $"重叠 {Overlaps(Boxes(window))} 对");
        Add("紧凑·不出界", Boxes(window).Max(b => b.Right) <= Layout.PanelWidth - Layout.Padding + 0.5,
            $"右缘 {Boxes(window).Max(b => b.Right):F1}");

        window.Capture(Path.Combine(_outDir, "compact.png"));

        window.SetCompact(false);
        App.Pump();

        Add("紧凑·切回原样", Math.Abs(window.Height - normal) < 0.5, $"{window.Height:F0}（原 {normal:F0}）");
    }

    private static Rect[] Boxes(MainWindow window) =>
        [.. window.CardsOnBoard.Select(v => new Rect(Canvas.GetLeft(v), Canvas.GetTop(v), v.Width, v.Height))];

    private static int Overlaps(Rect[] boxes)
    {
        int count = 0;
        for (int i = 0; i < boxes.Length; i++)
        {
            for (int j = i + 1; j < boxes.Length; j++)
            {
                var a = boxes[i];
                var b = boxes[j];
                a.Intersect(b);
                if (a.Width > 0.5 && a.Height > 0.5)
                {
                    count++;
                }
            }
        }

        return count;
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

    // ── 8. 待办能删能改 + 天气能换城市 ────────────────────────────
    private static void TestTodoAndCity(MainWindow window)
    {
        // ══ 城市：先测，免得中途改城市影响后面的截图 ══
        var common = WeatherCityStore.Common;
        Add("城市·常用 8 个", common.Count == 8, string.Join("/", common.Select(c => c.Name)));

        WeatherCityStore.ResetForTest();
        Add("城市·默认深圳", WeatherCityStore.Current.Name == "深圳" && Math.Abs(WeatherCityStore.Current.Lat - 22.541) < 0.001,
            $"{WeatherCityStore.Current.Name} {WeatherCityStore.Current.Lat}");

        var hangzhou = new WeatherCity { Name = "杭州", Admin1 = "浙江", Lat = 30.29365, Lon = 120.16142 };
        WeatherCityStore.Apply(hangzhou, persist: false);
        Add("城市·换完立刻生效", WeatherCityStore.Current.Name == "杭州",
            $"{WeatherCityStore.Current.Name} · {WeatherCityStore.Current.Sub}");

        Add("城市·样例天气跟着换", WeatherNow.Sample().City == "杭州", WeatherNow.Sample().City);

        // geocoding 的字段映射：喂固定 JSON，不依赖网络
        using (var doc = JsonDocument.Parse("""
            {"results":[
              {"name":"杭州","latitude":30.29365,"longitude":120.16142,"admin1":"浙江","country":"中国"},
              {"name":"杭州","latitude":30.06517,"longitude":102.19527,"admin1":"四川","country":"中国"}
            ]}
            """))
        {
            var parsed = WeatherService.ParseCities(doc.RootElement);
            Add("城市·geocoding 解析", parsed.Count == 2 && parsed[0].Name == "杭州"
                && Math.Abs(parsed[0].Lat - 30.29365) < 0.001 && parsed[1].Admin1 == "四川",
                parsed.Count == 0 ? "没解析出来" : $"{parsed.Count} 条：{parsed[0].Sub} / {parsed[1].Sub}");
        }

        using (var doc = JsonDocument.Parse("""{"generationtime_ms":0.28}"""))
        {
            Add("城市·无结果不崩", WeatherService.ParseCities(doc.RootElement).Count == 0, "空表");
        }

        using (var doc = JsonDocument.Parse("""{"results":[{"name":"怪数据","longitude":120.1}]}"""))
        {
            Add("城市·脏数据跳过", WeatherService.ParseCities(doc.RootElement).Count == 0, "缺 latitude 的那条被丢了");
        }

        // ══ 待办存储 ══
        var demo = new (string Text, bool Done)[]
        {
            ("接 DDC 亮度实测", true),
            ("整理图标库到 21 个", false),
            ("把每核占用接进采样器", false),
        };

        TodoStore.SetDemoForTest(demo);
        var target = TodoStore.Items[1];

        Add("待办·改名落库", TodoStore.UpdateText(target, "  整理图标库到 21 个（改）  ") && target.Text == "整理图标库到 21 个（改）",
            target.Text);

        Add("待办·空名不落库", !TodoStore.UpdateText(target, "   ") && target.Text == "整理图标库到 21 个（改）", "被拒");
        Add("待办·超长不落库", !TodoStore.UpdateText(target, new string('长', 61)), "61 字被拒");

        int versionBefore = TodoStore.Version;
        TodoStore.Remove(target);
        Add("待办·删得掉", TodoStore.IndexOf(target) < 0 && TodoStore.Items.Count == 2, $"剩 {TodoStore.Items.Count} 条");
        Add("待办·版本号变了", TodoStore.Version > versionBefore, $"{versionBefore} → {TodoStore.Version}");

        // 撤销 = 插回原位（不是追加到末尾）
        TodoStore.Insert(1, target);
        Add("待办·撤销回原位", TodoStore.IndexOf(target) == 1 && TodoStore.Items.Count == 3,
            $"回到第 {TodoStore.IndexOf(target)} 位");

        // ══ 待办卡：3 行够放，超了才滚 ══
        var three = MeasureTodoCard();
        Add("待办卡·3 条不滚", three.Scroll is not null && three.Scroll.ScrollableHeight < 0.5,
            three.Scroll is null ? "没找到 ScrollViewer" : $"可视 {three.Scroll.ViewportHeight:F0} / 内容 {three.Scroll.ExtentHeight:F0}");

        TodoStore.SetDemoForTest(
            ("一", false), ("二", false), ("三", false), ("四", false), ("五", false), ("六", true));

        var six = MeasureTodoCard();
        Add("待办卡·超过 3 条可滚", six.Scroll is not null && six.Scroll.ScrollableHeight > 30,
            six.Scroll is null ? "没找到 ScrollViewer" : $"可视 {six.Scroll.ViewportHeight:F0} / 内容 {six.Scroll.ExtentHeight:F0}");
        Add("待办卡·滚动条不可见", six.Scroll is not null && six.Scroll.ComputedVerticalScrollBarVisibility != Visibility.Visible,
            six.Scroll?.ComputedVerticalScrollBarVisibility.ToString() ?? "null");

        // 还原成截图用的那三条，别让后面的图变成 6 条测试数据
        TodoStore.SetDemoForTest(demo);
        WeatherCityStore.ResetForTest();

        // 两张 2× 图：清单浮层、换城市浮层
        CaptureOne(Path.Combine(_outDir, "todo-list.png"), TodoEditor.Build(() => { }), 312, 2);
        CaptureOne(Path.Combine(_outDir, "city-picker.png"), CityPicker.Build(() => { }), CityPicker.Width, 2);

        // 搜索结果是另一屏（常用区块换成结果列表），离线也要能拍
        CaptureOne(Path.Combine(_outDir, "city-picker-search.png"), CityPicker.Build(() => { }, null,
        [
            new WeatherCity { Name = "杭州", Admin1 = "浙江", Lat = 30.29365, Lon = 120.16142 },
            new WeatherCity { Name = "杭州", Admin1 = "四川", Lat = 30.06517, Lon = 102.19527 },
            new WeatherCity { Name = "杭州萧山国际机场", Admin1 = "浙江", Lat = 30.2295, Lon = 120.43445 },
        ]), CityPicker.Width, 2);

        _ = window;
    }

    /// <summary>按真机尺寸（356×124）量一张待办卡，返回里面的滚动区。</summary>
    private static (FrameworkElement View, ScrollViewer? Scroll) MeasureTodoCard()
    {
        var card = Views.Todo();
        card.View.Width = 356;
        card.View.Height = 124;
        card.View.Measure(new Size(356, 124));
        card.View.Arrange(new Rect(0, 0, 356, 124));
        card.View.UpdateLayout();
        App.Pump();

        return (card.View, Child<ScrollViewer>(card.View));
    }

    private static T? Child<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T hit)
        {
            return hit;
        }

        int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            if (Child<T>(System.Windows.Media.VisualTreeHelper.GetChild(root, i)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static void Add(string name, bool pass, string detail) =>
        Results.Add((name, pass, detail));

    private static string Report()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"知微 自检  {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine(new string('─', 62));

        foreach (var (name, pass, detail) in Results)
        {
            sb.AppendLine($"{(pass ? "✅" : "❌")}  {name,-16}{detail}");
        }

        int failed = Results.Count(r => !r.Pass);
        sb.AppendLine(new string('─', 62));
        sb.AppendLine($"{Results.Count} 项，通过 {Results.Count - failed}，失败 {failed}");
        return sb.ToString();
    }
}
