using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using BentoPanel.Controls;

namespace BentoPanel.Cards;

/// <summary>一张活着的卡：视图只建一次，之后每次 tick 只改文本和环。</summary>
public sealed class CardInstance
{
    public required FrameworkElement View { get; init; }

    /// <summary>1s 心跳。只允许改文本/百分比，禁止重建控件。</summary>
    public Action? Update { get; init; }
}

/// <summary>一张卡的静态定义：尺寸、标题、怎么建。</summary>
public sealed class CardDefinition
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public int Cols { get; init; } = 1;
    public int Rows { get; init; } = 1;
    public required Func<CardInstance> Create { get; init; }

    /// <summary>卡片管理列表里显示的图标（复用 Icon 表）。</summary>
    public IconKind Icon { get; init; } = IconKind.Card;

    /// <summary>卡片管理列表行首的 emoji 图标。矢量 Icon 在某些尺寸下渲染异常，emoji 稳定。</summary>
    public string Emoji { get; init; } = "▫️";

    /// <summary>这张卡在当前机器上该不该出现（没电池、没蓝牙就不出现）。null = 永远出现。</summary>
    public Func<bool>? Available { get; init; }

    /// <summary>卡片管理里显示的单位描述，如 2×1。</summary>
    public string SizeText => $"{Cols}×{Rows}";
}

/// <summary>卡片视图工厂。A 段先做 7 张，B 段往里加硬件详情卡。</summary>
public static partial class Views
{
    // ── 时钟：没有图标、没有标题，只有时间和日期 ──────────────────
    public static CardInstance Clock()
    {
        var time = new TextBlock
        {
            FontSize = 58,
            FontWeight = FontWeights.Medium,
            LineHeight = 60,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        };
        Typography.SetNumeralAlignment(time, FontNumeralAlignment.Tabular);
        time.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        var seconds = new TextBlock { FontSize = 17, FontWeight = FontWeights.Medium };
        seconds.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");

        var timeRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        timeRow.Children.Add(time);
        seconds.Margin = new Thickness(5, 0, 0, 9);
        timeRow.Children.Add(seconds);

        var date = new TextBlock { FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        date.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");

        var week = Kit.Pill("第 1 周");

        var bottom = new Grid { Margin = new Thickness(0, 11, 0, 0) };
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(week, 1);
        bottom.Children.Add(date);
        bottom.Children.Add(week);

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(timeRow);
        stack.Children.Add(bottom);

        var card = Kit.Card();
        card.Child = stack;

        void Update()
        {
            var now = DateTime.Now;
            time.Text = now.ToString("HH:mm");
            seconds.Text = now.ToString("ss");
            date.Text = $"周{"日一二三四五六"[(int)now.DayOfWeek]} · {now.Month} 月 {now.Day} 日";
            ((TextBlock)week.Child).Text = $"第 {System.Globalization.ISOWeek.GetWeekOfYear(now)} 周";
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }

    /// <summary>环形卡：CPU / 内存 / 存储 / 电量共用。</summary>
    public static CardInstance Ring(
        IconKind icon, string title, string iconKey, string tintKey,
        string progressKey, Func<(double Percent, string Sub)> sample)
    {
        var ring = new RingGauge { Width = 56, Height = 56, Percent = 0 };
        ring.SetResourceReference(RingGauge.TrackProperty, "TrackBrush");
        ring.SetResourceReference(RingGauge.ProgressProperty, progressKey);

        var center = new TextBlock
        {
            FontSize = 14,
            FontWeight = FontWeights.Medium,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Typography.SetNumeralAlignment(center, FontNumeralAlignment.Tabular);
        center.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        var ringHost = new Grid { VerticalAlignment = VerticalAlignment.Center };
        ringHost.Children.Add(ring);
        ringHost.Children.Add(center);

        var sub = Kit.Sub(string.Empty);
        sub.HorizontalAlignment = HorizontalAlignment.Center;

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = Kit.Header(icon, title, iconKey, tintKey);
        Grid.SetRow(ringHost, 1);
        Grid.SetRow(sub, 2);

        grid.Children.Add(header);
        grid.Children.Add(ringHost);
        grid.Children.Add(sub);

        var card = Kit.Card();
        card.Child = grid;

        void Update()
        {
            var (percent, text) = sample();
            ring.Percent = percent;
            center.Text = $"{percent:F0}%";
            sub.Text = text;
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }

    // ── 网络：上下行速率 ─────────────────────────────────────────
    public static CardInstance Network()
    {
        var down = Kit.Value("0", 18);
        var unit = Kit.Sub("MB/s");
        unit.Margin = new Thickness(3, 0, 0, 3);
        unit.VerticalAlignment = VerticalAlignment.Bottom;

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 0),
        };
        row.Children.Add(down);
        row.Children.Add(unit);

        var up = Kit.Sub("↑ 0 B/s");

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(row, 1);
        Grid.SetRow(up, 2);
        grid.Children.Add(Kit.Header(IconKind.Net, "网络", "DataGreenBrush", "TintGreenBrush"));
        grid.Children.Add(row);
        grid.Children.Add(up);

        var card = Kit.Card();
        card.Child = grid;

        void Update()
        {
            var (downBps, upBps, _) = Services.Metrics.Network();
            down.Text = Short(Services.Metrics.FormatBytes(downBps));
            unit.Text = ShortUnit(Services.Metrics.FormatBytes(downBps));
            up.Text = "↑ " + Services.Metrics.FormatBytes(upBps);
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }

    private static string Short(string formatted) => formatted.Split(' ')[0];

    private static string ShortUnit(string formatted)
    {
        var parts = formatted.Split(' ');
        return parts.Length > 1 ? parts[1] : "B/s";
    }

    // ── 版本 ────────────────────────────────────────────────────
    public static CardInstance Os()
    {
        var product = Kit.Value("Windows 10", 12.5);
        var display = Kit.Sub("22H2");
        display.Margin = new Thickness(0, 3, 0, 0);
        var build = Kit.Sub("19045.0");

        var stack = new StackPanel();
        stack.Children.Add(Kit.Header(IconKind.Win, "版本"));
        var spacer = new Border { Height = 8 };
        stack.Children.Add(spacer);
        stack.Children.Add(product);
        stack.Children.Add(display);
        stack.Children.Add(build);

        var card = Kit.Card();
        card.Child = stack;

        void Update()
        {
            var (name, ver, b) = Services.Metrics.OsParts();

            // 小卡只放得下 "Windows 10"，版本号交给下面的行
            var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            product.Text = words.Length > 2 ? string.Join(' ', words.Take(2)) : name;
            display.Text = ver;
            build.Text = b;
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }

    // ── 开机时长 ────────────────────────────────────────────────
    public static CardInstance Uptime()
    {
        var value = Kit.Value("0 小时", 16);
        var sub = Kit.Sub("—");

        var stack = new StackPanel();
        stack.Children.Add(Kit.Header(IconKind.Clock, "开机时长"));
        stack.Children.Add(new Border { Height = 8 });
        stack.Children.Add(value);
        sub.Margin = new Thickness(0, 3, 0, 0);
        stack.Children.Add(sub);

        var card = Kit.Card();
        card.Child = stack;

        void Update()
        {
            var t = Services.Metrics.Uptime;
            value.Text = Services.Metrics.FormatUptime(t);
            sub.Text = $"上次启动 {Services.Metrics.LastBootTime:HH:mm}";
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }

    // ── CPU 详情（2×1）：型号 + 大百分比 + 每核竖条 ─────────────
    public static CardInstance CpuDetail()
    {
        var model = new TextBlock
        {
            FontSize = 12.5,
            FontWeight = FontWeights.Medium,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 8, 2),
        };
        model.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        var percent = new TextBlock
        {
            FontSize = 19,
            FontWeight = FontWeights.Medium,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        Typography.SetNumeralAlignment(percent, FontNumeralAlignment.Tabular);
        percent.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        var top = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(percent, 1);
        top.Children.Add(model);
        top.Children.Add(percent);

        var bars = new CoreBars { Height = 24, Margin = new Thickness(0, 5, 0, 0) };
        bars.SetResourceReference(CoreBars.FillProperty, "DataBlueBrush");

        var sub = Kit.Sub("—");
        sub.Margin = new Thickness(0, 4, 0, 0);

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        Grid.SetRow(top, 1);
        Grid.SetRow(bars, 2);
        Grid.SetRow(sub, 4);

        grid.Children.Add(Kit.Header(IconKind.Cpu, "CPU 详情", "DataBlueBrush", "TintBlueBrush"));
        grid.Children.Add(top);
        grid.Children.Add(bars);
        grid.Children.Add(sub);

        var card = Kit.Card();
        card.Child = grid;

        model.Text = Services.Hardware.CpuModel;

        void Update()
        {
            bars.Values = Sampler.Cores;
            percent.Text = $"{Sampler.CpuPercent:F0}%";

            int physical = Services.Hardware.PhysicalCores;
            int logical = Services.Hardware.LogicalCores;
            string topology = physical > 0 && physical < logical ? $"{physical} 核 {logical} 线程" : $"{logical} 线程";

            string ghz = Services.Hardware.CpuGhzLive
                ? $"{Sampler.Ghz:F2} GHz"
                : $"基准 {Sampler.Ghz:F2} GHz";

            sub.Text = $"{ghz} · {topology}";
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }

    // ── 内存详情（2×1）：已用占比条 + 提交/分页 ─────────────────
    public static CardInstance MemoryDetail()
    {
        var used = Kit.Row("已用", "—");
        var avail = Kit.Row("可用", "—");
        var commit = Kit.Row("提交 / 分页", "—");

        var meter = new Meter { Height = 6, Margin = new Thickness(0, 5, 0, 7) };
        meter.SetResourceReference(Meter.TrackProperty, "TrackBrush");
        meter.SetResourceReference(Meter.FillProperty, "DataVioletBrush");

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // 已用行 + 占比条捆成一块，"提交" 行贴底，中间由星号行吃掉余量
        var usedBlock = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        usedBlock.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        usedBlock.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        meter.Margin = new Thickness(0, 5, 0, 0);
        Grid.SetRow(meter, 1);
        usedBlock.Children.Add(used.Root);
        usedBlock.Children.Add(meter);

        avail.Root.Margin = new Thickness(0, 7, 0, 0);

        Grid.SetRow(usedBlock, 1);
        Grid.SetRow(avail.Root, 2);
        Grid.SetRow(commit.Root, 4);

        grid.Children.Add(Kit.Header(IconKind.Mem, "内存详情", "DataVioletBrush", "TintVioletBrush"));
        grid.Children.Add(usedBlock);
        grid.Children.Add(avail.Root);
        grid.Children.Add(commit.Root);

        var card = Kit.Card();
        card.Child = grid;

        void Update()
        {
            var m = Sampler.Memory;
            used.Value.Text = $"{m.UsedGb:F1} / {m.TotalGb:F1} GB";
            avail.Value.Text = $"{m.AvailGb:F1} GB";
            commit.Value.Text = $"{m.CommitUsedGb:F1} / {m.PagefileGb:F1} GB";
            meter.Percent = m.Percent;
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }

    // ── 硬盘详情（2×2）：每个分区一行 + 占用条 + 合计 ───────────
    public static CardInstance DiskDetail()
    {
        var rows = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        var total = Kit.Sub("—");

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        Grid.SetRow(rows, 1);
        Grid.SetRow(total, 2);

        grid.Children.Add(Kit.Header(IconKind.Disk, "硬盘详情", "DataWarmBrush", "TintWarmBrush"));
        grid.Children.Add(rows);
        grid.Children.Add(total);

        var card = Kit.Card();
        card.Child = grid;

        var blocks = new List<(TextBlock Title, TextBlock Percent, Meter Meter, TextBlock Detail)>();

        void Rebuild(int count)
        {
            rows.Children.Clear();
            blocks.Clear();

            for (int i = 0; i < count; i++)
            {
                var title = Kit.Label("—", 10.5);
                var percent = new TextBlock
                {
                    FontSize = 10.5,
                    FontWeight = FontWeights.Medium,
                    HorizontalAlignment = HorizontalAlignment.Right,
                };
                Typography.SetNumeralAlignment(percent, FontNumeralAlignment.Tabular);
                percent.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

                var head = new Grid();
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetColumn(percent, 1);
                head.Children.Add(title);
                head.Children.Add(percent);

                var meter = new Meter { Height = 5, Margin = new Thickness(0, 5, 0, 0) };
                meter.SetResourceReference(Meter.TrackProperty, "TrackBrush");
                // 往下每个分区淡一档，一眼看出主次
                meter.SetResourceReference(Meter.FillProperty, "DataWarmBrush");
                meter.Opacity = i switch { 0 => 1.0, 1 => 0.62, _ => 0.38 };

                var detail = Kit.Sub("—", 10);
                detail.Margin = new Thickness(0, 3, 0, 0);

                var block = new StackPanel { Margin = new Thickness(0, 0, 0, 9) };
                block.Children.Add(head);
                block.Children.Add(meter);
                block.Children.Add(detail);
                rows.Children.Add(block);
                blocks.Add((title, percent, meter, detail));
            }
        }

        Rebuild(0);

        void Update()
        {
            var drives = Sampler.Drives;

            if (drives.Length != blocks.Count)
            {
                Rebuild(drives.Length);
            }

            double totalGb = 0;
            double usedGb = 0;

            for (int i = 0; i < drives.Length && i < blocks.Count; i++)
            {
                var d = drives[i];
                var b = blocks[i];
                b.Title.Text = $"{d.Letter}  {d.Label}";
                b.Percent.Text = $"{d.Percent:F0}%";
                b.Meter.Percent = d.Percent;
                b.Detail.Text = $"{Services.Metrics.FormatSize(d.UsedGb)} / {Services.Metrics.FormatSize(d.TotalGb)}";
                totalGb += d.TotalGb;
                usedGb += d.UsedGb;
            }

            total.Text = drives.Length == 0
                ? "没有可读的固定分区"
                : $"合计 {Services.Metrics.FormatSize(totalGb)} · 已用 {Services.Metrics.FormatSize(usedGb)}";
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }

    // ── 亮度（1×1）：点开弹控制中心 ─────────────────────────────
    public static CardInstance Brightness()
    {
        var value = Kit.Value("—", 18);
        var sub = Kit.Sub("点开调节");

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        stack.Children.Add(Kit.Header(IconKind.Sun, "亮度", "DataWarmBrush", "TintWarmBrush"));
        stack.Children.Add(new Border { Height = 7 });
        stack.Children.Add(value);
        sub.Margin = new Thickness(0, 2, 0, 0);
        stack.Children.Add(sub);

        var card = Kit.Card();
        card.Child = stack;
        MakeClickable(card, "brightness", Flyouts.BrightnessPanel);

        void Update()
        {
            var screens = Services.Displays.Dimmable;

            if (screens.Count == 0)
            {
                value.Text = "—";
                sub.Text = "无可用显示器";
                return;
            }

            var main = screens[0];
            value.Text = $"{main.Percent}%";
            sub.Text = screens.Count > 1 ? $"{screens.Count} 屏 · 点开" : "点开调节";
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }

    // ── 音量（1×1）：点开弹控制中心 ─────────────────────────────
    public static CardInstance VolumeCard()
    {
        var value = Kit.Value("—", 18);
        var sub = Kit.Sub("扬声器");

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        stack.Children.Add(Kit.Header(IconKind.Speaker, "音量", "DataBlueBrush", "TintBlueBrush"));
        stack.Children.Add(new Border { Height = 7 });
        stack.Children.Add(value);
        sub.Margin = new Thickness(0, 2, 0, 0);
        stack.Children.Add(sub);

        var card = Kit.Card();
        card.Child = stack;
        MakeClickable(card, "volume", () => Flyouts.VolumePanel());

        void Update()
        {
            if (!Services.Volume.Available)
            {
                value.Text = "—";
                sub.Text = "无播放设备";
                return;
            }

            value.Text = $"{Services.Volume.Percent}%";
            sub.Text = Services.Volume.Muted ? "已静音" : "扬声器";
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }

    /// <summary>整张卡可点：按下时吃掉事件，免得触发窗口拖动。点开只弹自己的那块浮层。</summary>
    private static void MakeClickable(Border card, string id, Func<FrameworkElement> build)
    {
        card.Tag = id;
        card.Cursor = System.Windows.Input.Cursors.Hand;
        card.MouseLeftButtonDown += (_, e) => e.Handled = true;
        card.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            Overlay.Current?.Toggle(card, build, Flyouts.Width);
        };
    }

    // ── 版本详情（2×1）：完整版本号 + 安装日期 + 已运行 ─────────
    public static CardInstance OsDetail()
    {
        var product = new TextBlock
        {
            FontSize = 12.5,
            FontWeight = FontWeights.Medium,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        product.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        var build = Kit.Sub("—");
        var installed = Kit.Sub("—");
        var uptime = Kit.Sub("—");

        build.Margin = new Thickness(0, 4, 0, 0);
        installed.Margin = new Thickness(0, 3, 0, 0);
        uptime.Margin = new Thickness(0, 3, 0, 0);

        // 标题钉在顶上，其余三行在剩下的空间里垂直居中，2×1 才不会上面挤下面空
        var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        body.Children.Add(product);
        body.Children.Add(build);
        body.Children.Add(installed);
        body.Children.Add(uptime);

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(body, 1);

        grid.Children.Add(Kit.Header(IconKind.Win, "版本详情"));
        grid.Children.Add(body);

        var card = Kit.Card();
        card.Child = grid;

        void Update()
        {
            var (name, edition, version, buildText, when) = Services.Hardware.OsDetail();

            // Win11 的 ProductName 仍然写着 "Windows 10"，用 build ≥ 22000 纠正
            bool isEleven = int.TryParse(buildText.Split('.')[0], out int major) && major >= 22000;
            string family = isEleven ? name.Replace("Windows 10", "Windows 11") : name;

            product.Text = $"{family} {edition}".Trim();
            build.Text = $"{version} · {buildText}";
            installed.Text = when is null ? "安装日期 未知" : $"安装于 {when:yyyy-MM-dd}";
            uptime.Text = $"已运行 {Services.Metrics.FormatUptime(Services.Metrics.Uptime)}";
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }
    // ── 汇率（2×1）：三种常用货币兑人民币 ──────────────────────
    public static CardInstance Fx()
    {
        string[] shown = ["USD", "EUR", "JPY"];
        (string Name, string Code)[] names = [("美元", "USD"), ("欧元", "EUR"), ("日元", "JPY")];

        var rows = new List<(string Code, TextBlock Value)>();
        var panel = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };

        foreach (var (cn, code) in names)
        {
            var value = new TextBlock
            {
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
            value.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

            var grid = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var label = Kit.Label($"{cn} {code}", 10.5);
            Grid.SetColumn(value, 1);
            grid.Children.Add(label);
            grid.Children.Add(value);
            panel.Children.Add(grid);
            rows.Add((code, value));
        }

        var stack = new StackPanel();
        stack.Children.Add(Kit.Header(IconKind.Swap, "汇率 · 兑人民币", "DataGreenBrush", "TintGreenBrush"));
        stack.Children.Add(panel);

        var card = Kit.Card();
        card.Child = stack;

        void Update()
        {
            var snapshot = Feeds.Fx;
            foreach (var (code, value) in rows)
            {
                var rate = snapshot?.Fx.FirstOrDefault(f => f.Code == code);
                value.Text = rate is null ? "—" : rate.Cny.ToString("0.0000");
            }
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }

    // ── 天气（2×1）：当前温度 + 天气 + 今日高低温 ────────────────
    public static CardInstance Weather()
    {
        var temp = new TextBlock { FontSize = 34, FontWeight = FontWeights.Medium, LineHeight = 38 };
        Typography.SetNumeralAlignment(temp, FontNumeralAlignment.Tabular);
        temp.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        var text = new TextBlock { FontSize = 11 };
        text.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");

        var range = Kit.Sub("—");

        var right = new StackPanel { Margin = new Thickness(11, 0, 0, 3), VerticalAlignment = VerticalAlignment.Bottom };
        right.Children.Add(text);
        range.Margin = new Thickness(0, 3, 0, 0);
        right.Children.Add(range);

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 2),
        };
        row.Children.Add(temp);
        row.Children.Add(right);

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(row, 1);

        // 标题行：「天气 ·」后面的城市名是个可点胶囊，箭头常驻 —— 悬停才浮出来的话没人找得到
        var cityName = new TextBlock
        {
            Text = Services.WeatherCityStore.Current.Name,
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
        };
        cityName.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        var cityRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };
        cityRow.Children.Add(cityName);

        var caret = CityPicker.Caret();
        caret.Margin = new Thickness(4, 2, 0, 0);
        cityRow.Children.Add(caret);

        var cityPill = new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(4, 1, 4, 1),
            Margin = new Thickness(4, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = System.Windows.Input.Cursors.Hand,
            Background = System.Windows.Media.Brushes.Transparent,
            Child = cityRow,
        };

        cityPill.MouseEnter += (_, _) => cityPill.SetResourceReference(Border.BackgroundProperty, "ChipBrush");
        cityPill.MouseLeave += (_, _) => cityPill.Background = System.Windows.Media.Brushes.Transparent;
        cityPill.MouseLeftButtonDown += (_, e) => e.Handled = true;
        cityPill.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            Overlay.Current?.Toggle(cityPill, () => CityPicker.Build(Update), CityPicker.Width);
        };

        var lead = new TextBlock
        {
            Text = "天气 ·",
            FontSize = 11.5,
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        lead.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");

        var title = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };
        title.Children.Add(lead);
        title.Children.Add(cityPill);

        var chip = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(7),
            VerticalAlignment = VerticalAlignment.Center,
        };
        chip.SetResourceReference(Border.BackgroundProperty, "TintBlueBrush");

        var cloud = new Icon(IconKind.Cloud, 13.2);
        cloud.SetResourceReference(Icon.ForegroundProperty, "DataBlueBrush");
        chip.Child = cloud;

        var header = new Grid { VerticalAlignment = VerticalAlignment.Top };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(title, 1);
        header.Children.Add(chip);
        header.Children.Add(title);

        grid.Children.Add(header);
        grid.Children.Add(row);

        var card = Kit.Card();
        card.Child = grid;
        MakeClickable(card, "weather", Flyouts.WeatherPanel);

        void Update()
        {
            cityName.Text = Services.WeatherCityStore.Current.Name;

            // 换城市的过程中：旧温度压暗、写"正在获取"，比清空成"—"少闪一下
            if (Feeds.WeatherSwitching)
            {
                temp.Opacity = 0.28;
                range.Opacity = 0.28;
                text.Text = "正在获取…";
                text.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
                return;
            }

            temp.Opacity = 1;
            range.Opacity = 1;
            text.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");

            var weather = Feeds.Weather;
            if (weather is null)
            {
                temp.Text = "—";
                text.Text = "等待数据";
                range.Text = string.Empty;
                return;
            }

            // 换城失败时 Feeds 里还是上一个城市的数据，宁可留白也不挂在错的城名下
            if (weather.City != Services.WeatherCityStore.Current.Name)
            {
                temp.Text = "—";
                text.Text = "没拉到数据";
                range.Text = string.Empty;
                return;
            }

            temp.Text = $"{weather.Temp:F0}°";
            text.Text = weather.Text;
            range.Text = $"最高 {weather.Max:F0}° 最低 {weather.Min:F0}°";
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }
}
