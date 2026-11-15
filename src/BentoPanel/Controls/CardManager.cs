using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using BentoPanel.Cards;

namespace BentoPanel.Controls;

/// <summary>
/// 卡片管理浮层。照 A 段定尺稿原样：两列、22 行、绿色开关、行高 31。
/// 点整行就能拨，右下角数字跟着变：关掉的卡不占位，其余按最矮列优先补洞。
/// </summary>
internal static class CardManager
{
    /// <summary>浮层宽度（外壳 660，内边距 16 两侧 → 内容 628）。</summary>
    public const double Width = 660;

    private const double ContentWidth = 628;
    private const double RowHeight = 31;
    private const double ColumnGap = 30;

    /// <summary>
    /// 左列偏系统与硬件，右列偏外设与内容 —— 跟定尺稿那块一模一样。
    /// 按列分组而不是按行铺：这台机器缺哪张卡只影响自己那一列，不会把整块面板往后错一位。
    /// </summary>
    private static readonly string[] LeftColumn =
    [
        "clock", "cpu", "cpu.detail", "memory", "memory.detail", "disk",
        "disk.detail", "network", "uptime", "fx", "music",
    ];

    private static readonly string[] RightColumn =
    [
        "wifi", "bt", "battery", "brightness", "volume", "mic", "gpu",
        "os", "os.detail", "market", "weather", "todo",
    ];

    public static FrameworkElement Build(Func<string, bool> visible, Action<string> toggle, Action? onClose = null)
    {
        var installed = Registry.Installed.ToDictionary(d => d.Id, d => d);

        var root = new StackPanel { Width = ContentWidth };

        var counter = new TextBlock { FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center };
        counter.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");

        var defs = LeftColumn.Concat(RightColumn).Where(installed.ContainsKey).Select(id => installed[id]).ToArray();

        void Refresh() =>
            counter.Text = $"已开 {defs.Count(d => visible(d.Id))} / {defs.Length} · 关掉的卡不占位，其余自动补位";

        Refresh();

        root.Children.Add(Header(defs.Length, onClose));

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Margin = new Thickness(0, 0, 0, 0);

        var left = new StackPanel();
        var right = new StackPanel();

        // 列间距 30：用两列各自的右/左边距做，而不是 Grid 的 ColumnSpacing（后者要 .NET 9+ 才有）
        left.Margin = new Thickness(0, 0, ColumnGap / 2, 0);
        right.Margin = new Thickness(ColumnGap / 2, 0, 0, 0);

        foreach (var id in LeftColumn)
        {
            if (installed.TryGetValue(id, out var def))
            {
                left.Children.Add(BuildRow(def, visible, toggle, Refresh));
            }
        }

        foreach (var id in RightColumn)
        {
            if (installed.TryGetValue(id, out var def))
            {
                right.Children.Add(BuildRow(def, visible, toggle, Refresh));
            }
        }

        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);

        root.Children.Add(grid);

        var foot = new Border
        {
            Margin = new Thickness(0, 10, 0, 0),
            Padding = new Thickness(0, 9, 0, 0),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = counter,
        };
        foot.SetResourceReference(Border.BorderBrushProperty, "MenuLineBrush");

        root.Children.Add(foot);
        return root;
    }

    /// <summary>自检用：这台机器上实际会出现的行数。</summary>
    internal static int RowCount =>
        LeftColumn.Concat(RightColumn).Distinct()
            .Count(id => Registry.Installed.Any(d => d.Id == id));

    // ── 零件 ─────────────────────────────────────────────────────

    private static FrameworkElement Header(int total, Action? onClose)
    {
        var grid = new Grid { Margin = new Thickness(1, 0, 1, 11) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var title = new TextBlock { Text = "卡片管理", FontSize = 13, FontWeight = FontWeights.Medium };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        var sub = new TextBlock
        {
            Text = total == 0 ? "没有可用的卡" : $"共 {total} 张",
            FontSize = 10.5,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
        };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");

        // ✕ 关闭按钮：右上角，跟"共 N 张"并排
        var close = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(7),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(12, 0, 0, 0),
            Cursor = Cursors.Hand,
            Background = Brushes.Transparent,
        };
        close.SetResourceReference(Border.BackgroundProperty, "TintInkBrush");
        var x = new Icon(IconKind.Close, 12);
        x.SetResourceReference(Icon.ForegroundProperty, "DimBrush");
        close.Child = x;

        // 悬停变亮一点，提示可点
        close.MouseEnter += (_, _) => close.SetResourceReference(Border.BackgroundProperty, "CardBorderBrush");
        close.MouseLeave += (_, _) => close.SetResourceReference(Border.BackgroundProperty, "TintInkBrush");
        close.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            onClose?.Invoke();
        };

        Grid.SetColumn(sub, 1);
        Grid.SetColumn(close, 2);
        grid.Children.Add(title);
        grid.Children.Add(sub);
        grid.Children.Add(close);
        return grid;
    }

    private static FrameworkElement BuildRow(
        CardDefinition def,
        Func<string, bool> visible,
        Action<string> toggle,
        Action refresh)
    {
        var name = new TextBlock
        {
            Text = def.Title,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        name.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");

        // 图标 chip：跟卡片标题行一样的 20px 圆角方块 + 12px 矢量图标。
        var iconChip = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(6),
            VerticalAlignment = VerticalAlignment.Center,
        };
        iconChip.SetResourceReference(Border.BackgroundProperty, "TintInkBrush");
        var iconGlyph = new Icon(def.Icon, 12);
        iconGlyph.SetResourceReference(Icon.ForegroundProperty, "TextBrush");
        iconChip.Child = iconGlyph;

        var nameWithIcon = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };
        nameWithIcon.Children.Add(iconChip);
        nameWithIcon.Children.Add(name);
        name.Margin = new Thickness(7, 0, 0, 0);

        var size = new TextBlock
        {
            Text = def.SizeText,
            FontSize = 10.5,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 9, 0),
        };
        size.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");

        var knob = new ToggleSwitch(visible(def.Id));

        var inner = new Grid();
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        Grid.SetColumn(size, 1);
        Grid.SetColumn(knob, 2);
        inner.Children.Add(nameWithIcon);
        inner.Children.Add(size);
        inner.Children.Add(knob);

        var row = new Border
        {
            Height = RowHeight,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(1, 0, 1, 0),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = inner,
        };
        row.SetResourceReference(Border.BorderBrushProperty, "MenuLineBrush");

        row.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;

            bool on = !knob.IsOn;
            knob.SetOn(on);
            ToggleVisual(row, name, size, on);
            toggle(def.Id);
            refresh();
        };

        ToggleVisual(row, name, size, knob.IsOn);
        return row;
    }

    private static void ToggleVisual(Border row, TextBlock name, TextBlock size, bool on)
    {
        name.SetResourceReference(TextBlock.ForegroundProperty, on ? "MutedBrush" : "DimBrush");
        row.Opacity = on ? 1.0 : 0.55;
        size.Opacity = on ? 1.0 : 0.7;
    }
}

/// <summary>绿色开关：31×18、圆角 9、滑块 14，拨动 120ms。跟设计稿一个尺寸。</summary>
internal sealed class ToggleSwitch : Grid
{
    private const double TrackWidth = 31;
    private const double TrackHeight = 18;
    private const double KnobSize = 14;
    private const double Travel = 13; // 2 → 15

    private readonly Border _track;
    private readonly Ellipse _knob;
    private readonly TranslateTransform _shift = new();
    private bool _on;

    public ToggleSwitch(bool on)
    {
        Width = TrackWidth;
        Height = TrackHeight;
        VerticalAlignment = VerticalAlignment.Center;
        IsHitTestVisible = false; // 点整行就够了，别让开关抢走行的事件

        _track = new Border { CornerRadius = new CornerRadius(TrackHeight / 2) };
        _track.SetResourceReference(Border.BackgroundProperty, on ? "ToggleOnBrush" : "ToggleOffBrush");

        _knob = new Ellipse
        {
            Width = KnobSize,
            Height = KnobSize,
            Fill = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 0, 0),
            RenderTransform = _shift,
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 2,
                ShadowDepth = 1,
                Direction = 270,
                Opacity = 0.28,
                Color = Colors.Black,
            },
        };

        _on = on;
        _shift.X = on ? Travel : 0;

        Children.Add(_track);
        Children.Add(_knob);
    }

    public bool IsOn => _on;

    public void SetOn(bool on)
    {
        if (_on == on)
        {
            return;
        }

        _on = on;
        _track.SetResourceReference(Border.BackgroundProperty, on ? "ToggleOnBrush" : "ToggleOffBrush");

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        double to = on ? Travel : 0;

        _shift.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(to, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease });
    }
}
