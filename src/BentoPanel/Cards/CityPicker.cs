using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using BentoPanel.Controls;
using BentoPanel.Services;

namespace BentoPanel.Cards;

/// <summary>
/// 换城市的浮层：8 个常用城市一点即换，或者打几个字走 Open-Meteo 的 geocoding。
/// 内容宽 280（外壳 312 = 280 + 两侧内边距 16），跟待办清单同一套浮层规格。
/// </summary>
internal static class CityPicker
{
    public const double Width = 312;

    private const double ContentWidth = 280;
    private const int DebounceMs = 300;

    /// <summary>
    /// 选中城市后的回调：让卡片立刻换成新城市名（天气数据随后到）。
    /// host 是承载它的浮层 —— 主面板不传，走 Overlay.Current；详情窗会传自己那份。
    /// </summary>
    public static FrameworkElement Build(Action onPicked, Overlay? host = null)
    {
        var overlay = host ?? Overlay.Current;

        var root = new StackPanel { Width = ContentWidth };
        root.Children.Add(Head(overlay));

        var placeholder = new TextBlock
        {
            Text = "城市名、拼音或英文",
            FontSize = 12,
            Margin = new Thickness(9, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        placeholder.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");

        var input = new TextBox
        {
            FontSize = 12,
            Padding = new Thickness(8, 6, 8, 6),
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            MaxLength = 24,
        };
        input.SetResourceReference(Control.ForegroundProperty, "TextBrush");

        // 圆角外壳套着无边框输入框：WPF 的 TextBox 默认是直角边框，跟浮层的圆角对不上
        var box = new Border
        {
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 12),
        };
        box.SetResourceReference(Border.BorderBrushProperty, "TrackBrush");
        box.SetResourceReference(Border.BackgroundProperty, "ChipBrush");

        var grid = new Grid();
        grid.Children.Add(input);
        grid.Children.Add(placeholder);
        box.Child = grid;
        root.Children.Add(box);

        // ── 常用 ──
        var commonTitle = GroupTitle("常用");
        var pills = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
        root.Children.Add(commonTitle);
        root.Children.Add(pills);

        // ── 搜索结果 ──
        var resultTitle = GroupTitle("搜索结果");
        resultTitle.Margin = new Thickness(1, 14, 0, 0);
        var resultList = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        root.Children.Add(resultTitle);
        root.Children.Add(resultList);

        var hint = Kit.Sub("城市数据来自 Open-Meteo · 选中立即刷新", 10);
        hint.Margin = new Thickness(1, 14, 0, 0);
        hint.TextWrapping = TextWrapping.Wrap;
        root.Children.Add(hint);

        // ── 状态 ──
        int queryToken = 0;

        void RenderCommon()
        {
            pills.Children.Clear();
            foreach (var city in WeatherCityStore.Common)
            {
                pills.Children.Add(Pill(city, WeatherCityStore.Current.SameAs(city), Pick));
            }

            commonTitle.Visibility = Visibility.Visible;
            pills.Visibility = Visibility.Visible;
            resultTitle.Visibility = Visibility.Collapsed;
            resultList.Visibility = Visibility.Collapsed;
        }

        void RenderNotice(string text)
        {
            resultList.Children.Clear();
            var notice = Kit.Sub(text, 10.5);
            notice.Margin = new Thickness(1, 0, 0, 0);
            notice.TextWrapping = TextWrapping.Wrap;
            resultList.Children.Add(notice);
        }

        void RenderResults(IReadOnlyList<WeatherCity> cities, string query)
        {
            // 打字太快时，早先发出去的那次请求可能后到，用它自己的 token 判断要不要丢
            if (query != input.Text.Trim())
            {
                return;
            }

            resultList.Children.Clear();
            resultTitle.Text = cities.Count > 0 ? $"搜索结果 {cities.Count}" : "搜索结果";

            if (cities.Count == 0)
            {
                RenderNotice($"没找到「{query}」\n试试拼音或英文名，比如 Hangzhou");
                return;
            }

            foreach (var city in cities)
            {
                resultList.Children.Add(ResultRow(city, WeatherCityStore.Current.SameAs(city), Pick));
            }
        }

        void Pick(WeatherCity city)
        {
            WeatherCityStore.Apply(city);

            // 先把 WeatherSwitching 置上再重画，卡片这一帧就是"新城市名 + 旧温度压暗"
            var refresh = Feeds.RefreshWeatherAsync();

            overlay?.Hide();
            onPicked();
            _ = refresh;
        }

        async void OnSearch()
        {
            var query = input.Text.Trim();
            int token = ++queryToken;

            if (query.Length == 0)
            {
                RenderCommon();
                return;
            }

            commonTitle.Visibility = Visibility.Collapsed;
            pills.Visibility = Visibility.Collapsed;
            resultTitle.Visibility = Visibility.Visible;
            resultList.Visibility = Visibility.Visible;

            var cities = await WeatherService.SearchCitiesAsync(query);

            // 这中间又改了字，或者浮层已经关了，就作废
            if (token != queryToken)
            {
                return;
            }

            RenderResults(cities, query);
        }

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(DebounceMs) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            OnSearch();
        };

        input.TextChanged += (_, _) =>
        {
            placeholder.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            timer.Stop();
            timer.Start();
        };

        input.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                overlay?.Hide();
            }
        };

        // 浮层收起时内容会被整个丢掉，定时器要跟着停，别在后台继续发请求
        root.Unloaded += (_, _) =>
        {
            timer.Stop();
            queryToken++;
        };

        input.Loaded += (_, _) => input.Focus();
        RenderCommon();
        return root;
    }

    // ── 零件 ─────────────────────────────────────────────────────

    private static Grid Head(Overlay? overlay)
    {
        var grid = new Grid { Margin = new Thickness(1, 0, 0, 10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var title = new TextBlock { Text = "选择城市", FontSize = 13, FontWeight = FontWeights.Medium };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        var close = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(6),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            Background = Brushes.Transparent,
            Child = Cross(10),
        };

        close.MouseEnter += (_, _) => close.SetResourceReference(Border.BackgroundProperty, "ChipBrush");
        close.MouseLeave += (_, _) => close.Background = Brushes.Transparent;
        close.MouseLeftButtonDown += (_, e) => e.Handled = true;
        close.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            overlay?.Hide();
        };

        Grid.SetColumn(close, 1);
        grid.Children.Add(title);
        grid.Children.Add(close);
        return grid;
    }

    private static TextBlock GroupTitle(string text)
    {
        var tb = new TextBlock { Text = text, FontSize = 10, Margin = new Thickness(1, 0, 0, 0) };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
        return tb;
    }

    /// <summary>常用城市胶囊。选中的那个用蓝淡底 + 蓝字，一眼看出当前在哪儿。</summary>
    private static Border Pill(WeatherCity city, bool selected, Action<WeatherCity> pick)
    {
        var label = new TextBlock
        {
            Text = city.Name,
            FontSize = 11.5,
            Margin = new Thickness(1, 0, 1, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, selected ? "DataBlueBrush" : "MutedBrush");

        var pill = new Border
        {
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(9, 4, 9, 4),
            Margin = new Thickness(0, 0, 6, 6),
            Cursor = Cursors.Hand,
            Child = label,
        };
        pill.SetResourceReference(Border.BackgroundProperty, selected ? "TintBlueBrush" : "ChipBrush");

        if (!selected)
        {
            pill.MouseEnter += (_, _) => pill.SetResourceReference(Border.BackgroundProperty, "TrackBrush");
            pill.MouseLeave += (_, _) => pill.SetResourceReference(Border.BackgroundProperty, "ChipBrush");
        }

        pill.MouseLeftButtonDown += (_, e) => e.Handled = true;
        pill.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            pick(city);
        };

        return pill;
    }

    /// <summary>一条搜索结果：城市名 + 省份，选中的打勾。整行可点。</summary>
    private static Border ResultRow(WeatherCity city, bool selected, Action<WeatherCity> pick)
    {
        var name = new TextBlock { Text = city.Name, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
        name.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        var sub = new TextBlock { Text = city.Sub, FontSize = 10 };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(name);
        texts.Children.Add(sub);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(texts);

        if (selected)
        {
            var tick = new Icon(IconKind.Check, 11, "DataBlueBrush");
            tick.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(tick, 1);
            grid.Children.Add(tick);
        }

        var row = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(7, 5, 7, 5),
            Margin = new Thickness(0, 0, 0, 2),
            Cursor = Cursors.Hand,
            Background = Brushes.Transparent,
            Child = grid,
        };

        row.MouseEnter += (_, _) => row.SetResourceReference(Border.BackgroundProperty, "ChipBrush");
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        row.MouseLeftButtonDown += (_, e) => e.Handled = true;
        row.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            pick(city);
        };

        return row;
    }

    /// <summary>10×10 的叉，笔画直接在最终像素坐标上画，不做缩放，免得粗细跟着变。</summary>
    internal static Path Cross(double size)
    {
        double s = size;
        var line = new Path
        {
            Data = Geometry.Parse($"M{s * 0.16} {s * 0.16}L{s * 0.84} {s * 0.84}M{s * 0.84} {s * 0.16}L{s * 0.16} {s * 0.84}"),
            StrokeThickness = 1.3,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Stretch = Stretch.None,
            Width = s,
            Height = s,
            SnapsToDevicePixels = true,
        };
        line.SetResourceReference(Shape.StrokeProperty, "DimBrush");
        return line;
    }

    /// <summary>7px 宽的小箭头，放城市名后面当"这里能点"的提示。坐标按最终像素写，不做缩放。</summary>
    internal static Path Caret()
    {
        var line = new Path
        {
            Data = Geometry.Parse("M1 2.2L3.5 4.7L6 2.2"),
            StrokeThickness = 1.15,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Stretch = Stretch.None,
            Width = 7,
            Height = 5,
            SnapsToDevicePixels = true,
            VerticalAlignment = VerticalAlignment.Center,
        };
        line.SetResourceReference(Shape.StrokeProperty, "DimBrush");
        return line;
    }
}
