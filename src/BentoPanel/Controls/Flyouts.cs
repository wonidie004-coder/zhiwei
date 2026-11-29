using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using BentoPanel.Services;

namespace BentoPanel.Controls;

/// <summary>
/// 四个浮层的内容：亮度、音量、麦克风、透明度。各浮层彻底分开，点哪张卡弹哪个。
/// 统一 14px 细条 + 18px 图标版式（FlyoutBar 默认 40px 粗条是给旧版/透明度用的，这里显式传 14）。
/// 图标放在条外面，避免低百分比时填充被图标盖住。
/// </summary>
internal static class Flyouts
{
    /// <summary>浮层宽度（外壳 360，内边距 16 两侧 → 内容 328）。</summary>
    public const double Width = 360;

    private const double ContentWidth = 328;
    private const int DebounceMs = 120;

    // ── 亮度 ─────────────────────────────────────────────────────

    public static FrameworkElement BrightnessPanel()
    {
        var dimmable = Displays.Dimmable;
        var root = new StackPanel { Width = ContentWidth };

        root.Children.Add(Header("亮度", dimmable.Count == 0 ? "没有可调的屏" : $"{dimmable.Count} 块屏"));

        if (dimmable.Count == 0)
        {
            var empty = Kit.Sub("没有屏响应 DDC/CI，可能是转接器或 KVM 不传亮度");
            empty.Margin = new Thickness(1, 0, 1, 2);
            empty.TextWrapping = TextWrapping.Wrap;
            root.Children.Add(empty);
            return root;
        }

        for (int i = 0; i < dimmable.Count; i++)
        {
            var block = BrightnessRow(dimmable[i]);
            block.Margin = new Thickness(0, i == 0 ? 0 : 13, 0, 0);
            root.Children.Add(block);
        }

        return root;
    }

    private static FrameworkElement BrightnessRow(Display display)
    {
        var percent = ValueText($"{display.Percent}%");

        var head = new Grid { Margin = new Thickness(1, 0, 1, 7) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var name = Kit.Label(display.Label, 10.5);
        name.VerticalAlignment = VerticalAlignment.Center;

        Grid.SetColumn(percent, 1);
        head.Children.Add(name);
        head.Children.Add(percent);

        var bar = new FlyoutBar(14) { FillBrushKey = "DataWarmBrush" };
        bar.SetPercent(display.Percent);

        var wrap = BarRow(IconKind.Sun, "DataWarmBrush", bar, 18);

        var debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(DebounceMs) };
        debounce.Tick += (_, _) =>
        {
            debounce.Stop();
            Write(display, (int)Math.Round(bar.Percent));
        };

        // 拖动中只改数字，别碰硬件 —— DDC 一次写 55~60ms，跟着走会卡死
        bar.Scrub += value =>
        {
            percent.Text = $"{(int)Math.Round(value)}%";
            debounce.Stop();
            debounce.Start();
        };

        // 松手立刻写，写完读回校正（有些屏会把值吸附到自己的档位）
        bar.Commit += value =>
        {
            debounce.Stop();
            Write(display, (int)Math.Round(value), readBack: true,
                apply: p => bar.Dispatcher.Invoke(() =>
                {
                    bar.SetPercent(p);
                    percent.Text = $"{p}%";
                }));
        };

        var block = new StackPanel();
        block.Children.Add(head);
        block.Children.Add(wrap);
        return block;
    }

    private static void Write(Display display, int percent, bool readBack = false, Action<int>? apply = null)
    {
        Task.Run(() =>
        {
            Displays.SetBrightness(display, percent);

            if (!readBack)
            {
                apply?.Invoke(percent);
                return;
            }

            Thread.Sleep(160);
            int actual = Displays.ReadBrightness(display);
            apply?.Invoke(actual);
        });
    }

    // ── 音量 ─────────────────────────────────────────────────────

    public static FrameworkElement VolumePanel(double? overridePercent = null, bool? overrideMuted = null)
    {
        var root = new StackPanel { Width = ContentWidth };

        root.Children.Add(Header("音量", Volume.Available ? "扬声器 · 默认播放设备" : "没有播放设备"));

        if (!Volume.Available)
        {
            var empty = Kit.Sub("系统里没找到默认播放设备");
            empty.Margin = new Thickness(1, 0, 1, 2);
            root.Children.Add(empty);
            return root;
        }

        var bar = new FlyoutBar(14) { JumpOnClick = false, FillBrushKey = "DataBlueBrush" }; // 点一下 = 静音开关，不跳音量
        bar.SetPercent(overridePercent ?? Volume.Percent);
        bar.Muted = overrideMuted ?? Volume.Muted;

        var wrap = BarRow(IconKind.Speaker, "DataBlueBrush", bar, 18);

        var hint = Kit.Sub("点一下条 = 静音");
        hint.VerticalAlignment = VerticalAlignment.Center;

        var mute = new MuteChip();
        mute.SetMuted(Volume.Muted);

        var foot = new Grid { Margin = new Thickness(1, 12, 1, 0) };
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        Grid.SetColumn(mute.Root, 1);
        foot.Children.Add(hint);
        foot.Children.Add(mute.Root);

        // 拖动 = 明确要调音量。静音状态下拖条，按 Windows 惯例顺手解除静音，
        // 否则用户会以为"拖了没反应"（值在变，喇叭还是哑的）
        bar.Scrub += value =>
        {
            if (bar.Muted)
            {
                bar.Muted = false;
                mute.SetMuted(false);
            }

            Volume.Set((int)Math.Round(value), false);
        };

        bar.Commit += value =>
        {
            if (bar.Muted)
            {
                bar.Muted = false;
                mute.SetMuted(false);
            }

            Volume.Set((int)Math.Round(value), false);
        };

        // 点一下（没有拖动）= 静音开关：音量值不动，只降调换图标
        bar.Tap += () =>
        {
            bool muted = !bar.Muted;
            bar.Muted = muted;
            Volume.Set((int)Math.Round(bar.Percent), muted);
            mute.SetMuted(muted);
        };

        mute.Root.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            bool muted = !bar.Muted;
            bar.Muted = muted;
            Volume.Set((int)Math.Round(bar.Percent), muted);
            mute.SetMuted(muted);
        };

        root.Children.Add(wrap);
        root.Children.Add(foot);
        return root;
    }

    // ── 麦克风 ─────────────────────────────────────────────────────

    /// <summary>
    /// 麦克风浮层：实时电平条（测试麦克风）+ 录音音量横条 + 启用/关闭开关。
    /// 电平条走 WASAPI IAudioMeterInformation 每 50ms 读峰值；音量走 eCapture 音量；开关走静音。
    /// </summary>
    public static FrameworkElement MicPanel()
    {
        var root = new StackPanel { Width = ContentWidth };

        root.Children.Add(Header("麦克风", Mic.Available ? "默认录音设备" : (Mic.Scanning ? "正在检测" : "没有录音设备")));

        if (!Mic.Available)
        {
            var empty = Kit.Sub(Mic.Scanning ? "正在检测麦克风…" : "系统里没找到麦克风");
            empty.Margin = new Thickness(1, 0, 1, 2);
            root.Children.Add(empty);
            return root;
        }

        // ── 实时电平条（声音检测） ──
        var meterLabel = Kit.Label("声音检测", 10.5);
        meterLabel.Margin = new Thickness(1, 0, 1, 6);

        var meter = new Meter { Height = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 14) };
        meter.SetResourceReference(Meter.TrackProperty, "TrackBrush");
        meter.SetResourceReference(Meter.FillProperty, "DataBlueBrush");

        var meterRow = new Grid();
        meterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
        meterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var meterIcon = new Icon(IconKind.SoundWave, 18) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        meterIcon.SetResourceReference(Icon.ForegroundProperty, "DataBlueBrush");

        Grid.SetColumn(meter, 1);
        meterRow.Children.Add(meterIcon);
        meterRow.Children.Add(meter);

        root.Children.Add(meterLabel);
        root.Children.Add(meterRow);

        // 电平刷新：50ms 一次读峰值，驱动 Meter 填充实时跳动
        var meterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        meterTimer.Tick += (_, _) =>
        {
            Mic.ReadPeak();
            meter.Percent = Mic.PeakLevel * 100;
        };
        meterTimer.Start();

        var bar = new FlyoutBar(14) { JumpOnClick = false, FillBrushKey = "DataBlueBrush" };
        bar.SetPercent(Mic.Percent);
        bar.Muted = Mic.Muted;

        var wrap = BarRow(IconKind.Mic, "DataBlueBrush", bar, 18);

        var hint = Kit.Sub("录音音量");
        hint.VerticalAlignment = VerticalAlignment.Center;

        var mute = new MicChip();
        mute.SetMuted(Mic.Muted);

        var foot = new Grid { Margin = new Thickness(1, 12, 1, 0) };
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        Grid.SetColumn(mute.Root, 1);
        foot.Children.Add(hint);
        foot.Children.Add(mute.Root);

        // 拖动音量条 = 调麦克风输入音量；静音状态下拖条顺手解除静音（跟音量一致）
        bar.Scrub += value =>
        {
            if (bar.Muted)
            {
                bar.Muted = false;
                mute.SetMuted(false);
                Mic.Toggle(); // 解除静音
            }

            Mic.Set((int)Math.Round(value));
        };

        bar.Commit += value =>
        {
            if (bar.Muted)
            {
                bar.Muted = false;
                mute.SetMuted(false);
                Mic.Toggle();
            }

            Mic.Set((int)Math.Round(value));
        };

        // 点开关胶囊 = 启用/关闭麦克风
        mute.Root.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            bool muted = Mic.Toggle();
            bar.Muted = muted;
            mute.SetMuted(muted);
        };

        root.Children.Add(wrap);
        root.Children.Add(foot);

        // 浮层关掉后停掉电平刷新，别让定时器空转
        root.Unloaded += (_, _) => meterTimer.Stop();

        return root;
    }

    // ── 透明度（毛玻璃主题） ─────────────────────────────────────

    /// <summary>
    /// 透明度调节浮层：横向长条，标题 + 横滑杆 + 百分比并排一行，贴在面板底部。
    /// 拖动只改 UI（Scrub），松手才落盘（Commit，由 MainWindow 写回存档）。
    /// </summary>
    public static FrameworkElement OpacityPanel(Action<double> onCommit)
    {
        // 极简横向长条：清晰图标 + 滑杆 + 模糊图标 + 百分比，一行放完（去掉长标题，靠两端语义图标表达）
        var root = new Grid { Width = ContentWidth };
        root.ToolTip = "毛玻璃透明度";
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // 左：清晰图标（对焦准确、边缘锐利）
        var sharp = new Icon(IconKind.Sharp, 16) { VerticalAlignment = VerticalAlignment.Center };
        sharp.SetResourceReference(Icon.ForegroundProperty, "DimBrush");

        // 滑杆 0~100 映射到真实透明度 [MinGlassOpacity, MaxGlassOpacity]（即 40%~100%），
        // 避免左半段（0~40%）拖了没反应——之前 GlassOpacity 被 clamp 到 0.4，滑杆却还显示 0~40
        double ToOpacity(double pct) => Themes.MinGlassOpacity + pct / 100.0 * (Themes.MaxGlassOpacity - Themes.MinGlassOpacity);
        string PctText(double pct) => $"{(int)Math.Round(ToOpacity(pct) * 100)}%";

        // 中：横滑杆（14px 细条，跟其它浮层一致）
        var bar = new FlyoutBar(14) { FillBrushKey = "DataBlueBrush" };
        double initialPct = (Themes.GlassOpacity - Themes.MinGlassOpacity) / (Themes.MaxGlassOpacity - Themes.MinGlassOpacity) * 100;
        bar.SetPercent(initialPct);
        bar.VerticalAlignment = VerticalAlignment.Center;
        bar.Margin = new Thickness(10, 0, 10, 0);

        // 右：模糊图标（光斑散焦虚化）
        var blur = new Icon(IconKind.Blur, 16) { VerticalAlignment = VerticalAlignment.Center };
        blur.SetResourceReference(Icon.ForegroundProperty, "DimBrush");

        // 最右：百分比
        var percent = ValueText(PctText(initialPct));
        percent.VerticalAlignment = VerticalAlignment.Center;
        percent.Margin = new Thickness(8, 0, 0, 0);

        Grid.SetColumn(sharp, 0);
        Grid.SetColumn(bar, 1);
        Grid.SetColumn(blur, 2);
        Grid.SetColumn(percent, 3);
        root.Children.Add(sharp);
        root.Children.Add(bar);
        root.Children.Add(blur);
        root.Children.Add(percent);

        bar.Scrub += value =>
        {
            Themes.SetGlassOpacity(ToOpacity(value));
            percent.Text = PctText(value);
        };

        bar.Commit += value =>
        {
            double opacity = ToOpacity(value);
            Themes.SetGlassOpacity(opacity);
            percent.Text = PctText(value);
            onCommit(opacity);
        };

        return root;
    }

    // ── 天气（16 天预报） ─────────────────────────────────────

    public static FrameworkElement WeatherPanel()
    {
        var root = new StackPanel { Width = ContentWidth };
        var weather = Feeds.Weather;

        string sub = weather is null
            ? WeatherCityStore.Current.Name
            : $"{WeatherCityStore.Current.Name} · 更新于 {Feeds.WeatherAt:HH:mm}";
        root.Children.Add(Header("未来 16 天", sub));

        if (weather is null || weather.Days.Count == 0)
        {
            var empty = Kit.Sub("天气数据还没拉到，稍后再试");
            empty.Margin = new Thickness(1, 0, 1, 2);
            root.Children.Add(empty);
            return root;
        }

        var days = weather.Days;
        double gMin = days.Min(d => d.Min);
        double gMax = days.Max(d => d.Max);

        for (int i = 0; i < days.Count; i++)
        {
            var row = DayRow(days[i], i, gMin, gMax);
            row.Margin = new Thickness(0, i == 0 ? 0 : 7, 0, 0);
            root.Children.Add(row);
        }

        return root;
    }

    private static FrameworkElement DayRow(WeatherDay day, int index, double gMin, double gMax)
    {
        bool today = index == 0;

        var row = new Grid { Height = 26, Cursor = Cursors.Hand };

        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });

        // 日期
        var date = new TextBlock
        {
            Text = today ? "今天" : DayName(day.Date),
            FontSize = 11.5,
            FontWeight = today ? FontWeights.Medium : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center,
        };
        date.SetResourceReference(TextBlock.ForegroundProperty, today ? "TextBrush" : "MutedBrush");

        // 天气图标
        var icon = new Icon(WeatherService.IconOf(day.Code), 15)
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        icon.SetResourceReference(Icon.ForegroundProperty, "DataBlueBrush");

        // 天气文字
        var text = new TextBlock
        {
            Text = day.Text,
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
        };
        text.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");

        // 最低温
        var low = new TextBlock
        {
            Text = $"{day.Min:F0}°",
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        low.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");

        // 橙色温度区间条
        var bar = TempBar(day.Min, day.Max, gMin, gMax);

        // 最高温
        var high = new TextBlock
        {
            Text = $"{day.Max:F0}°",
            FontSize = 11.5,
            FontWeight = FontWeights.Medium,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        high.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        Grid.SetColumn(date, 0);
        Grid.SetColumn(icon, 1);
        Grid.SetColumn(text, 2);
        Grid.SetColumn(low, 3);
        Grid.SetColumn(bar, 4);
        Grid.SetColumn(high, 5);

        row.Children.Add(date);
        row.Children.Add(icon);
        row.Children.Add(text);
        row.Children.Add(low);
        row.Children.Add(bar);
        row.Children.Add(high);

        // 点某一天 → 弹详情窗口
        row.MouseLeftButtonDown += (_, e) => e.Handled = true;
        row.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            Overlay.Current?.Hide();
            MainWindow.Current?.OpenWeatherDetail(day);
        };

        return row;
    }

    private static string DayName(DateTime d)
    {
        if (d.Date == DateTime.Today)
        {
            return "今天";
        }

        if (d.Date == DateTime.Today.AddDays(1))
        {
            return "明天";
        }

        string[] names = ["周日", "周一", "周二", "周三", "周四", "周五", "周六"];
        return names[(int)d.DayOfWeek];
    }

    /// <summary>橙色温度区间条：16 天的温度范围映射到一条细轨，当天 [min,max] 是一个橙色胶囊。</summary>
    private static FrameworkElement TempBar(double min, double max, double gMin, double gMax)
    {
        double span = Math.Max(0.5, gMax - gMin);
        double left = Math.Clamp((min - gMin) / span, 0, 1);
        double width = Math.Clamp((max - min) / span, 0.04, 1);
        double rest = Math.Max(0, 1 - left - width);

        var grid = new Grid
        {
            Height = 14,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 8, 0),
        };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(left, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.04, width), GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, rest), GridUnitType.Star) });

        var track = new Border
        {
            CornerRadius = new CornerRadius(2),
            Height = 4,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumnSpan(track, 3);
        track.SetResourceReference(Border.BackgroundProperty, "TrackBrush");

        var capsule = new Border
        {
            CornerRadius = new CornerRadius(5),
            Height = 10,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(capsule, 1);
        capsule.SetResourceReference(Border.BackgroundProperty, "DataWarmBrush");

        grid.Children.Add(track);
        grid.Children.Add(capsule);
        return grid;
    }

    // ── 零件 ─────────────────────────────────────────────────────

    private static FrameworkElement Header(string title, string subtitle)
    {
        var grid = new Grid { Margin = new Thickness(1, 0, 2, 13) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var label = new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontWeight = FontWeights.Medium,
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        var right = new TextBlock
        {
            Text = subtitle,
            FontSize = 10.5,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(10, 0, 0, 0),
        };
        right.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");

        Grid.SetColumn(right, 1);
        grid.Children.Add(label);
        grid.Children.Add(right);
        return grid;
    }

    /// <summary>图标在条外：左边图标位，右边是条。图标默认 25px，可传更小的配细条。</summary>
    private static FrameworkElement BarRow(IconKind kind, string brushKey, FlyoutBar bar, double iconSize = 25)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var icon = new Icon(kind, iconSize) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(Icon.ForegroundProperty, brushKey);

        Grid.SetColumn(bar, 1);
        grid.Children.Add(icon);
        grid.Children.Add(bar);
        return grid;
    }

    private static TextBlock ValueText(string text)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 10.5,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Typography.SetNumeralAlignment(tb, FontNumeralAlignment.Tabular);
        tb.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        return tb;
    }

    /// <summary>静音胶囊：常态灰底，静音后变蓝底蓝字（跟设计稿一样）。</summary>
    private sealed class MuteChip
    {
        private readonly Icon _glyph;
        private readonly TextBlock _label;

        public MuteChip()
        {
            _glyph = new Icon(IconKind.Speaker, 12.5) { VerticalAlignment = VerticalAlignment.Center };
            _label = new TextBlock
            {
                Text = "静音",
                FontSize = 11,
                Margin = new Thickness(5, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };

            var inner = new StackPanel { Orientation = Orientation.Horizontal };
            inner.Children.Add(_glyph);
            inner.Children.Add(_label);

            Root = new Border
            {
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(11, 5, 12, 5),
                Child = inner,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent,
            };
        }

        public Border Root { get; }

        public void SetMuted(bool muted)
        {
            _label.Text = muted ? "取消静音" : "静音";
            _glyph.Kind = muted ? IconKind.SpeakerOff : IconKind.Speaker;

            Root.SetResourceReference(Border.BackgroundProperty, muted ? "TintBlueBrush" : "ChipBrush");
            _label.SetResourceReference(TextBlock.ForegroundProperty, muted ? "DataBlueBrush" : "MutedBrush");
            _glyph.SetResourceReference(Icon.ForegroundProperty, muted ? "DataBlueBrush" : "MutedBrush");
        }
    }

    /// <summary>麦克风开关胶囊：常态灰底"启用"，关闭后蓝底"关闭"。</summary>
    private sealed class MicChip
    {
        private readonly Icon _glyph;
        private readonly TextBlock _label;

        public MicChip()
        {
            _glyph = new Icon(IconKind.Mic, 12.5) { VerticalAlignment = VerticalAlignment.Center };
            _label = new TextBlock
            {
                Text = "启用",
                FontSize = 11,
                Margin = new Thickness(5, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };

            var inner = new StackPanel { Orientation = Orientation.Horizontal };
            inner.Children.Add(_glyph);
            inner.Children.Add(_label);

            Root = new Border
            {
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(11, 5, 12, 5),
                Child = inner,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent,
            };
        }

        public Border Root { get; }

        public void SetMuted(bool muted)
        {
            _label.Text = muted ? "关闭" : "启用";
            _glyph.Kind = muted ? IconKind.MicOff : IconKind.Mic;

            Root.SetResourceReference(Border.BackgroundProperty, muted ? "TintBlueBrush" : "ChipBrush");
            _label.SetResourceReference(TextBlock.ForegroundProperty, muted ? "DataBlueBrush" : "MutedBrush");
            _glyph.SetResourceReference(Icon.ForegroundProperty, muted ? "DataBlueBrush" : "MutedBrush");
        }
    }
}
