using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace BentoPanel.Controls;

/// <summary>
/// 卡片零件：外壳、标题行、大数字、脚注。
/// 全部用 DynamicResource 取色，切主题时不需要重建任何控件。
/// </summary>
public static class Kit
{
    public const double CardRadius = 17;

    // 紧凑模式把卡片内边距一并收窄，竖向省下的 6px 正好补上变矮的行高，
    // 内容区高度两种模式都是 98px，详情卡不会被挤到裁字。
    public static double PadX => Board.Layout.Mode == Board.Density.Compact ? 13 : 14;

    public static double PadY => Board.Layout.Mode == Board.Density.Compact ? 9 : 12;

    private static Style? _cardStyle;

    /// <summary>卡片外壳：白卡 + 0.5 描边 + 悬停抬 4% 白罩。</summary>
    public static Border Card()
    {
        var border = new Border
        {
            CornerRadius = new CornerRadius(CardRadius),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(PadX, PadY, PadX, PadY),
            SnapsToDevicePixels = true,
            Style = CardStyle(),
        };

        border.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
        return border;
    }

    private static Style CardStyle()
    {
        if (_cardStyle is not null)
        {
            return _cardStyle;
        }

        var style = new Style(typeof(Border));
        style.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("CardBrush")));

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("CardHoverBrush")));
        style.Triggers.Add(hover);

        _cardStyle = style;
        return style;
    }

    /// <summary>标题行：22px 圆角方块（同色 11% 淡底）+ 图标 + 标题。</summary>
    public static Grid Header(IconKind kind, string title, string iconKey = "TextBrush", string tintKey = "TintInkBrush")
    {
        var grid = new Grid { VerticalAlignment = VerticalAlignment.Top };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var chip = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(7),
            VerticalAlignment = VerticalAlignment.Center,
        };
        chip.SetResourceReference(Border.BackgroundProperty, tintKey);

        var icon = new Icon(kind, 13.2);
        icon.SetResourceReference(Icon.ForegroundProperty, iconKey);
        chip.Child = icon;

        var label = new TextBlock
        {
            Text = title,
            FontSize = 11.5,
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");

        Grid.SetColumn(label, 1);
        grid.Children.Add(chip);
        grid.Children.Add(label);
        return grid;
    }

    /// <summary>大数字。等宽数字，1s 刷新时宽度不跳。</summary>
    public static TextBlock Value(string text, double size = 24)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = FontWeights.Medium,
            LineHeight = size * 1.1,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        Typography.SetNumeralAlignment(tb, FontNumeralAlignment.Tabular);
        tb.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        return tb;
    }

    /// <summary>脚注：10.5px 的第三层级灰。</summary>
    public static TextBlock Sub(string text, double size = 10.5)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = size,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        Typography.SetNumeralAlignment(tb, FontNumeralAlignment.Tabular);
        tb.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
        return tb;
    }

    /// <summary>胶囊：周数、单位这类小标签。</summary>
    public static Border Pill(string text)
    {
        var tb = new TextBlock { Text = text, FontSize = 9.5 };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");

        var border = new Border
        {
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(7, 2.5, 7, 2.5),
            VerticalAlignment = VerticalAlignment.Center,
            Child = tb,
        };
        border.SetResourceReference(Border.BackgroundProperty, "ChipBrush");
        return border;
    }

    public static TextBlock Label(string text, double size = 11.5)
    {
        var tb = new TextBlock { Text = text, FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        return tb;
    }

    /// <summary>左右一行：左边灰标签，右边等宽数字。返回的 Value 留着每秒改字。</summary>
    public static StatRow Row(string label, string value = "—", double valueSize = 11.5)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var left = Label(label, 10.5);
        left.VerticalAlignment = VerticalAlignment.Center;

        var right = new TextBlock
        {
            Text = value,
            FontSize = valueSize,
            FontWeight = FontWeights.Medium,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        Typography.SetNumeralAlignment(right, FontNumeralAlignment.Tabular);
        right.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);

        return new StatRow { Root = grid, Label = left, Value = right };
    }

    public static StackPanel Column(double gap = 0)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical };
        if (gap > 0)
        {
            // WPF 的 StackPanel 没有 gap，用一个透明占位当间距
            panel.Margin = new Thickness(0);
        }

        return panel;
    }
}

/// <summary>一行"标签 + 数值"，Value 直接改文本，不重建控件。</summary>
public sealed class StatRow
{
    public required Grid Root { get; init; }
    public required TextBlock Label { get; init; }
    public required TextBlock Value { get; init; }
}
