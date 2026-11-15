using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using BentoPanel.Controls;
using BentoPanel.Services;

namespace BentoPanel.Cards;

public static partial class Views
{
    // ── 音乐（3×1）：封面 + 标题歌手 + 进度 + 播放键 ─────────────
    public static CardInstance Music()
    {
        var cover = new Border
        {
            Width = 64,
            Height = 64,
            CornerRadius = new CornerRadius(14),
            VerticalAlignment = VerticalAlignment.Center,
            Background = Brushes.Transparent,
        };
        cover.SetResourceReference(Border.BackgroundProperty, "ChipBrush");

        var coverIcon = new Icon(IconKind.Music, 24) { HorizontalAlignment = HorizontalAlignment.Center };
        coverIcon.SetResourceReference(Icon.ForegroundProperty, "DimBrush");
        cover.Child = coverIcon;

        var title = new TextBlock
        {
            Text = "没有正在播放的内容",
            FontSize = 13,
            FontWeight = FontWeights.Medium,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        var artist = Kit.Sub("打开任意播放器就会显示在这里");
        artist.Margin = new Thickness(0, 2, 0, 0);

        var meter = new Meter { Height = 4, Margin = new Thickness(0, 9, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        meter.SetResourceReference(Meter.TrackProperty, "TrackBrush");
        meter.SetResourceReference(Meter.FillProperty, "DataBlueBrush");

        var elapsed = Kit.Sub("0:00", 9.5);
        elapsed.Margin = new Thickness(8, 0, 0, 0);
        elapsed.MinWidth = 30;

        var total = Kit.Sub("/ 0:00", 9.5);
        total.Margin = new Thickness(3, 0, 0, 0);

        var progress = new Grid { Margin = new Thickness(0, 0, 12, 0) };
        progress.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        progress.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        progress.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(elapsed, 1);
        Grid.SetColumn(total, 2);
        progress.Children.Add(meter);
        progress.Children.Add(elapsed);
        progress.Children.Add(total);

        var play = new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(16),
            VerticalAlignment = VerticalAlignment.Center,
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
        };
        play.SetResourceReference(Border.BackgroundProperty, "ChipBrush");

        var playIcon = new Icon(IconKind.Play, 14);
        playIcon.SetResourceReference(Icon.ForegroundProperty, "TextBrush");
        play.Child = playIcon;

        play.MouseLeftButtonDown += (_, e) => e.Handled = true;
        play.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            _ = Media.ToggleAsync();
        };

        var info = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(title);
        info.Children.Add(artist);
        info.Children.Add(progress);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        Grid.SetColumn(info, 1);
        Grid.SetColumn(play, 2);
        grid.Children.Add(cover);
        grid.Children.Add(info);
        grid.Children.Add(play);

        var card = Kit.Card();
        card.Child = grid;

        void Update()
        {
            if (!Media.HasSession)
            {
                title.Text = "没有正在播放的内容";
                artist.Text = "打开任意播放器就会显示在这里";
                meter.Percent = 0;
                elapsed.Text = "0:00";
                total.Text = "/ 0:00";
                playIcon.Kind = IconKind.Play;
                return;
            }

            title.Text = string.IsNullOrWhiteSpace(Media.Title) ? "未知曲目" : Media.Title;
            artist.Text = string.IsNullOrWhiteSpace(Media.Artist) ? "未知艺术家" : Media.Artist;

            double duration = Media.Duration;
            meter.Percent = duration > 0 ? Math.Clamp(Media.Position / duration * 100, 0, 100) : 0;
            elapsed.Text = Clock(Media.Position);
            total.Text = "/ " + Clock(duration);
            playIcon.Kind = Media.Playing ? IconKind.Pause : IconKind.Play;

            if (Media.Cover is not null)
            {
                if (cover.Child is not Image)
                {
                    cover.Child = new Image { Stretch = Stretch.UniformToFill };
                    ((Border)cover).ClipToBounds = true;
                }

                ((Image)cover.Child).Source = Media.Cover;
            }
            else if (cover.Child is Image)
            {
                cover.Child = coverIcon;
            }
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }

    private static string Clock(double seconds)
    {
        if (seconds <= 0 || double.IsNaN(seconds))
        {
            return "0:00";
        }

        var t = TimeSpan.FromSeconds(seconds);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    // ── 待办（3×1）：勾掉就打折，点一下切换 ─────────────────────
    public static CardInstance Todo()
    {
        var list = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        var rows = new List<(TodoItem Item, Border Box, Icon Tick, TextBlock Text)>();

        var empty = Kit.Sub("还没有待办，点右上角的 + 添加");
        empty.Margin = new Thickness(0, 8, 0, 0);

        var count = new TextBlock { FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center };
        count.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");

        var add = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(7),
            Margin = new Thickness(6, 0, 0, 0),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
        };
        add.SetResourceReference(Border.BackgroundProperty, "ChipBrush");

        var plus = new Icon(IconKind.Plus, 12);
        plus.SetResourceReference(Icon.ForegroundProperty, "MutedBrush");
        add.Child = plus;

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var headerContent = Kit.Header(IconKind.Check, "待办", "DataGreenBrush", "TintGreenBrush");
        Grid.SetColumn(count, 1);
        Grid.SetColumn(add, 2);
        header.Children.Add(headerContent);
        header.Children.Add(count);
        header.Children.Add(add);

        var root = new StackPanel();
        root.Children.Add(header);
        root.Children.Add(empty);
        root.Children.Add(list);

        var card = Kit.Card();
        card.Child = root;

        void EnsureRows()
        {
            var items = TodoStore.Items;

            if (rows.Count == items.Count)
            {
                return;
            }

            list.Children.Clear();
            rows.Clear();
            empty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            foreach (var item in items)
            {
                var box = new Border
                {
                    Width = 15,
                    Height = 15,
                    CornerRadius = new CornerRadius(5),
                    BorderThickness = new Thickness(1.5),
                    VerticalAlignment = VerticalAlignment.Center,
                    Cursor = Cursors.Hand,
                };
                box.SetResourceReference(Border.BorderBrushProperty, "TrackBrush");

                var tick = new Icon(IconKind.Check, 9) { Visibility = Visibility.Collapsed };
                tick.SetResourceReference(Icon.ForegroundProperty, "DataGreenBrush");
                box.Child = tick;

                var text = new TextBlock
                {
                    Text = item.Text,
                    FontSize = 11,
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                };
                text.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

                var row = new Grid { Margin = new Thickness(0, 0, 0, 5) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Grid.SetColumn(text, 1);
                row.Children.Add(box);
                row.Children.Add(text);

                var captured = item;
                row.MouseLeftButtonDown += (_, e) => e.Handled = true;
                row.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    TodoStore.Toggle(captured);
                    Update();
                };

                list.Children.Add(row);
                rows.Add((item, box, tick, text));
            }
        }

        add.MouseLeftButtonDown += (_, e) => e.Handled = true;
        add.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            // 待办编辑也是面板内浮层：外壳 312 = 内容 280 + 两侧内边距
            Overlay.Current?.Toggle(add, () => TodoEditor.Build(() => { EnsureRows(); Update(); }), 312,
                OverlayMotion.Rise);
        };

        void Update()
        {
            var items = TodoStore.Items;
            EnsureRows();

            for (int i = 0; i < rows.Count && i < items.Count; i++)
            {
                var (item, box, tick, text) = rows[i];
                bool done = items[i].Done;

                tick.Visibility = done ? Visibility.Visible : Visibility.Collapsed;
                box.SetResourceReference(Border.BackgroundProperty, done ? "TintGreenBrush" : "ChipBrush");
                text.Text = items[i].Text;
                text.TextDecorations = done ? TextDecorations.Strikethrough : null;
                text.Opacity = done ? 0.55 : 1.0;
                _ = item;
            }

            int doneCount = items.Count(i => i.Done);
            count.Text = items.Count == 0 ? string.Empty : $"{doneCount}/{items.Count}";
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }
    // ── Wi-Fi（1×1）─────────────────────────────────────────────
    public static CardInstance Wifi()
    {
        var value = Kit.Value("—", 13);
        var sub = Kit.Sub("—");
        sub.Margin = new Thickness(0, 2, 0, 0);

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        stack.Children.Add(Kit.Header(IconKind.Wifi, "Wi-Fi", "DataBlueBrush", "TintBlueBrush"));
        stack.Children.Add(new Border { Height = 7 });
        stack.Children.Add(value);
        stack.Children.Add(sub);

        var card = Kit.Card();
        card.Child = stack;

        void Update()
        {
            var wifi = Peripherals.Wifi();
            value.Text = wifi.Ssid;

            if (!wifi.Connected)
            {
                sub.Text = "未连接";
            }
            else if (wifi.Ssid == "有线网络")
            {
                sub.Text = "有线连接";
            }
            else if (wifi.SignalBars <= 0)
            {
                sub.Text = "已连接";
            }
            else
            {
                sub.Text = $"已连接 · 信号 {wifi.SignalBars}/5";
            }
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }

    // ── 蓝牙（1×1）──────────────────────────────────────────────
    public static CardInstance Bluetooth()
    {
        var value = Kit.Value("—", 13);
        var sub = Kit.Sub("—");
        sub.Margin = new Thickness(0, 2, 0, 0);

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        stack.Children.Add(Kit.Header(IconKind.Bt, "蓝牙", "DataBlueBrush", "TintBlueBrush"));
        stack.Children.Add(new Border { Height = 7 });
        stack.Children.Add(value);
        stack.Children.Add(sub);

        var card = Kit.Card();
        card.Child = stack;

        void Update()
        {
            var bt = Peripherals.Bluetooth();
            if (!bt.Present)
            {
                value.Text = "无适配器";
                sub.Text = string.Empty;
                return;
            }

            value.Text = bt.On ? "已开启" : "已关闭";
            sub.Text = string.IsNullOrWhiteSpace(bt.Name) || bt.Name == "蓝牙"
                ? (bt.On ? "适配器已就绪" : "适配器已关闭")
                : bt.Name;
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }

    // ── 显卡（1×1）──────────────────────────────────────────────
    public static CardInstance Gpu()
    {
        var value = Kit.Value("—", 12.5);
        value.TextWrapping = TextWrapping.Wrap;
        value.MaxHeight = 34;

        var sub = Kit.Sub("—");
        sub.Margin = new Thickness(0, 3, 0, 0);

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        stack.Children.Add(Kit.Header(IconKind.Display, "显卡", "DataBlueBrush", "TintBlueBrush"));
        stack.Children.Add(new Border { Height = 7 });
        stack.Children.Add(value);
        stack.Children.Add(sub);

        var card = Kit.Card();
        card.Child = stack;

        void Update()
        {
            var gpu = Peripherals.Gpu();
            value.Text = gpu.Name;
            sub.Text = gpu.MemoryGb >= 0.5 ? $"{gpu.MemoryGb:F0} GB 显存" : "—";
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }

    // ── 电量（1×1，台式机上不会出现）────────────────────────────
    public static CardInstance Battery()
    {
        var value = Kit.Value("—", 18);
        var sub = Kit.Sub("—");
        sub.Margin = new Thickness(0, 2, 0, 0);

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        stack.Children.Add(Kit.Header(IconKind.Bat, "电量", "DataGreenBrush", "TintGreenBrush"));
        stack.Children.Add(new Border { Height = 7 });
        stack.Children.Add(value);
        stack.Children.Add(sub);

        var card = Kit.Card();
        card.Child = stack;

        void Update()
        {
            var battery = Peripherals.Battery();
            if (!battery.Present)
            {
                value.Text = "无电池";
                sub.Text = "台式机";
                return;
            }

            value.Text = $"{battery.Percent}%";
            sub.Text = battery.Charging
                ? "正在充电"
                : battery.MinutesLeft > 0 ? $"剩余 {battery.MinutesLeft / 60} 小时 {battery.MinutesLeft % 60} 分" : "使用电池";
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }

    // ── 麦克风（1×1）：点开弹录音音量 + 开关 ─────────────────────
    public static CardInstance Mic()
    {
        var value = Kit.Value("已开启", 13);
        var sub = Kit.Sub("点开调节");
        sub.Margin = new Thickness(0, 2, 0, 0);

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        stack.Children.Add(Kit.Header(IconKind.Mic, "麦克风", "DataBlueBrush", "TintBlueBrush"));
        stack.Children.Add(new Border { Height = 7 });
        stack.Children.Add(value);
        stack.Children.Add(sub);

        var card = Kit.Card();
        card.Child = stack;
        MakeClickable(card, "mic", () => Flyouts.MicPanel());

        void Update()
        {
            if (!Services.Mic.Available)
            {
                if (Services.Mic.Scanning)
                {
                    value.Text = "扫描中";
                    sub.Text = "正在检测麦克风";
                }
                else
                {
                    value.Text = "无设备";
                    sub.Text = "没有找到麦克风";
                }
                return;
            }

            bool muted = Services.Mic.Muted;
            value.Text = muted ? "已关闭" : "已开启";
            sub.Text = muted ? "点开启用" : "点开调节";
        }

        Update();
        return new CardInstance { View = card, Update = Update };
    }
}
