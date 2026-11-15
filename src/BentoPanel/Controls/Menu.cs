using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Documents;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

namespace BentoPanel.Controls;

/// <summary>菜单里的一行。分隔线用 <see cref="Menu.Separator"/>。</summary>
internal sealed record MenuEntry
{
    /// <summary>1px 分隔线。三组分隔：视图 → 内容 → 系统。</summary>
    public static readonly MenuEntry Separator = new() { Text = "" };

    public required string Text { get; init; }
    public IconKind? Icon { get; init; }
    public string? Shortcut { get; init; }
    public bool Checkable { get; init; }
    public bool Checked { get; init; }
    public bool Danger { get; init; }
    public Action? Click { get; init; }
    public Func<MenuEntry[]>? Submenu { get; init; }

    /// <summary>主题行用：三格色板（底 / 卡 / 强调）。</summary>
    public Color[]? Swatch { get; init; }
}

/// <summary>
/// 自绘右键菜单。系统 ContextMenu 那套方框打勾、宋体字、▸ 小三角全部不要。
/// Popup 用 StaysOpen=true 自管关闭：点面板任意处 / 按 Esc / 窗口失去激活，都关。
/// 子菜单是第二个 Popup，悬停 140ms 才弹，离开 300ms 才收，划过去不会闪。
/// </summary>
internal sealed class AppMenu
{
    private const double Width = 238;
    private const double SubWidth = 214;
    private const double ItemHeight = 34;

    private static AppMenu? _active;

    internal static bool IsOpen => _active is not null;

    internal static AppMenu? Active => _active;

    private readonly Window _host;
    private readonly Popup _popup;
    private readonly Border _shell;
    private readonly StackPanel _stack;

    private readonly List<(Border Row, Func<MenuEntry[]> Build)> _subRows = [];

    private Popup? _sub;
    private Border? _subAnchor;
    private DispatcherTimer? _subOpenTimer;
    private DispatcherTimer? _subCloseTimer;

    private AppMenu(Window host)
    {
        _host = host;
        _stack = new StackPanel();

        _shell = new Border
        {
            Width = Width,
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6),
            Child = _stack,
            Effect = new DropShadowEffect
            {
                BlurRadius = 24,
                ShadowDepth = 7,
                Direction = 270,
                Opacity = 0.16,
                Color = Colors.Black,
            },
        };
        _shell.SetResourceReference(Border.BackgroundProperty, "MenuBgBrush");
        _shell.SetResourceReference(Border.BorderBrushProperty, "MenuLineBrush");

        _popup = new Popup
        {
            Child = _shell,
            AllowsTransparency = true,
            StaysOpen = true,
            Placement = PlacementMode.AbsolutePoint,
            PopupAnimation = PopupAnimation.None,
        };
    }

    /// <summary>在窗口坐标 <paramref name="point"/> 处弹出菜单。</summary>
    internal static void Show(Window host, Point point, MenuEntry[] entries)
    {
        CloseAll();

        var menu = new AppMenu(host);
        menu.Fill(entries);

        // 先量高度再定位：菜单靠近屏幕底边时向上翻，不会只露一半
        menu._shell.Measure(new Size(Width, double.PositiveInfinity));
        double height = menu._shell.DesiredSize.Height;

        var (left, top) = ClampToDesktop(host, point, Width, height);

        menu._popup.HorizontalOffset = left;
        menu._popup.VerticalOffset = top;
        menu._popup.IsOpen = true;

        _active = menu;
        host.PreviewMouseDown += menu.OnHostMouseDown;
        host.Deactivated += menu.OnHostDeactivated;
    }

    internal static void CloseAll() => _active?.Close();

    /// <summary>Esc 用：菜单优先于浮层。</summary>
    internal static bool HandleEscape()
    {
        if (_active is null)
        {
            return false;
        }

        _active.Close();
        return true;
    }

    private void OnHostMouseDown(object sender, MouseButtonEventArgs e) => Close();

    private void OnHostDeactivated(object? sender, EventArgs e) => Close();

    private void Close()
    {
        CloseSub();

        _popup.IsOpen = false;

        if (ReferenceEquals(_active, this))
        {
            _active = null;
        }

        _host.PreviewMouseDown -= OnHostMouseDown;
        _host.Deactivated -= OnHostDeactivated;
    }

    // ── 内容 ─────────────────────────────────────────────────────

    private void Fill(MenuEntry[] entries)
    {
        foreach (var entry in entries)
        {
            if (entry.Text.Length == 0 && entry.Click is null && entry.Submenu is null)
            {
                _stack.Children.Add(new Border
                {
                    Height = 1,
                    Margin = new Thickness(8, 5, 8, 5),
                }.Also(b => b.SetResourceReference(Border.BackgroundProperty, "MenuLineBrush")));

                continue;
            }

            _stack.Children.Add(BuildRow(entry));
        }
    }

    private Border BuildRow(MenuEntry entry)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(15) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // 勾位：不用方框，勾了才浮出来
        var tick = new Path
        {
            Data = Geometry.Parse("M3.2 8.4 L6.4 11.6 L12.8 4.6"),
            StrokeThickness = 2.1,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 15,
            Height = 15,
            HorizontalAlignment = HorizontalAlignment.Left,
            Visibility = entry.Checked ? Visibility.Visible : Visibility.Hidden,
        };
        tick.SetResourceReference(Shape.StrokeProperty, "CheckBrush");
        grid.Children.Add(tick);

        // 第二列：图标 或 色板
        FrameworkElement? glyph = null;

        if (entry.Swatch is { Length: 3 } swatch)
        {
            var strip = new Border
            {
                CornerRadius = new CornerRadius(5),
                Margin = new Thickness(3, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = SwatchRow(swatch),
            };
            strip.SetResourceReference(Border.BorderBrushProperty, "MenuLineBrush");
            strip.BorderThickness = new Thickness(1);
            glyph = strip;
        }
        else if (entry.Icon is IconKind kind)
        {
            var icon = new Icon(kind, 15)
            {
                Margin = new Thickness(3, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.62,
            };
            icon.SetResourceReference(Icon.ForegroundProperty, entry.Danger ? "DangerBrush" : "MutedBrush");
            glyph = icon;
        }

        if (glyph is not null)
        {
            Grid.SetColumn(glyph, 1);
            grid.Children.Add(glyph);
        }

        var label = new TextBlock
        {
            Text = entry.Text,
            FontSize = 12.5,
            Margin = new Thickness(9, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, entry.Danger ? "DangerBrush" : "TextBrush");

        Grid.SetColumn(label, 2);
        grid.Children.Add(label);

        if (entry.Shortcut is { Length: > 0 })
        {
            var key = new TextBlock
            {
                Text = entry.Shortcut,
                FontSize = 10.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0),
            };
            Typography.SetNumeralAlignment(key, FontNumeralAlignment.Tabular);
            key.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");

            Grid.SetColumn(key, 3);
            grid.Children.Add(key);
        }
        else if (entry.Submenu is not null)
        {
            var arrow = new Path
            {
                Data = Geometry.Parse("M6 3.6 L10.4 8 L6 12.4"),
                StrokeThickness = 1.7,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 13,
                Height = 13,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            arrow.SetResourceReference(Shape.StrokeProperty, "DimBrush");

            Grid.SetColumn(arrow, 3);
            grid.Children.Add(arrow);
        }

        var row = new Border
        {
            Height = ItemHeight,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(6, 0, 8, 0),
            Background = Brushes.Transparent,
            Child = grid,
            Cursor = entry.Click is null && entry.Submenu is null ? Cursors.Arrow : Cursors.Hand,
        };

        row.MouseEnter += (_, _) =>
        {
            row.SetResourceReference(Border.BackgroundProperty, "MenuHoverBrush");

            if (entry.Submenu is not null)
            {
                QueueSub(row, entry.Submenu);
            }
            else
            {
                // 只是划过别的行，别把已经弹出来的子菜单一起停掉 —— 让它自己超时收
                CancelSubOpen();
                QueueSubClose();
            }
        };

        row.MouseLeave += (_, _) =>
        {
            row.Background = Brushes.Transparent;

            if (entry.Submenu is not null)
            {
                QueueSubClose();
            }
        };

        if (entry.Click is Action action)
        {
            row.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                Close();
                action();
            };
        }

        if (entry.Submenu is Func<MenuEntry[]> build)
        {
            _subRows.Add((row, build));
        }

        return row;
    }

    /// <summary>冒烟用：直接把第一个子菜单（主题）弹出来，不用真的悬停。</summary>
    internal void OpenFirstSubmenuForTest()
    {
        if (_subRows.Count > 0)
        {
            OpenSub(_subRows[0].Row, _subRows[0].Build);
        }
    }

    private static FrameworkElement SwatchRow(Color[] colors)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };

        for (int i = 0; i < colors.Length; i++)
        {
            var block = new Border
            {
                Width = i == 1 ? 13 : 11,
                Height = 16,
                Background = new SolidColorBrush(colors[i]),
            };
            panel.Children.Add(block);
        }

        return panel;
    }

    // ── 子菜单 ───────────────────────────────────────────────────

    private void QueueSub(Border anchor, Func<MenuEntry[]> build)
    {
        CancelSub();

        _subOpenTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
        _subOpenTimer.Tick += (_, _) =>
        {
            _subOpenTimer?.Stop();
            OpenSub(anchor, build);
        };
        _subOpenTimer.Start();
    }

    private void CancelSub()
    {
        CancelSubOpen();

        _subCloseTimer?.Stop();
        _subCloseTimer = null;
    }

    private void CancelSubOpen()
    {
        _subOpenTimer?.Stop();
        _subOpenTimer = null;
    }

    private void OpenSub(Border anchor, Func<MenuEntry[]> build)
    {
        CloseSub();

        var stack = new StackPanel();
        var shell = new Border
        {
            Width = SubWidth,
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6),
            Child = stack,
            Effect = new DropShadowEffect
            {
                BlurRadius = 24,
                ShadowDepth = 7,
                Direction = 270,
                Opacity = 0.16,
                Color = Colors.Black,
            },
        };
        shell.SetResourceReference(Border.BackgroundProperty, "MenuBgBrush");
        shell.SetResourceReference(Border.BorderBrushProperty, "MenuLineBrush");

        foreach (var entry in build())
        {
            stack.Children.Add(BuildSubRow(entry));
        }

        var popup = new Popup
        {
            Child = shell,
            AllowsTransparency = true,
            StaysOpen = true,
            Placement = PlacementMode.Right,
            PlacementTarget = anchor,
            HorizontalOffset = -8,
            VerticalOffset = -6,
            PopupAnimation = PopupAnimation.None,
        };

        // 左边放不下就翻到左侧，别让子菜单顶出屏幕
        var rowScreen = anchor.PointToScreen(new Point(anchor.ActualWidth, 0));
        var matrix = PresentationSource.FromVisual(anchor)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        double rightEdge = matrix.Transform(rowScreen).X + SubWidth;

        if (rightEdge > SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 8)
        {
            popup.Placement = PlacementMode.Left;
            popup.HorizontalOffset = 8;
        }

        popup.IsOpen = true;
        shell.MouseEnter += (_, _) => CancelSub();
        shell.MouseLeave += (_, _) => QueueSubClose();

        // 子菜单开着的时候，主菜单那一行保持高亮，看得出是从哪一行展开的
        anchor.SetResourceReference(Border.BackgroundProperty, "MenuHoverBrush");

        _sub = popup;
        _subAnchor = anchor;
    }

    private Border BuildSubRow(MenuEntry entry)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(15) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var tick = new Path
        {
            Data = Geometry.Parse("M3.2 8.4 L6.4 11.6 L12.8 4.6"),
            StrokeThickness = 2.1,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 15,
            Height = 15,
            HorizontalAlignment = HorizontalAlignment.Left,
            Visibility = entry.Checked ? Visibility.Visible : Visibility.Hidden,
        };
        tick.SetResourceReference(Shape.StrokeProperty, "CheckBrush");
        grid.Children.Add(tick);

        if (entry.Swatch is { Length: 3 } swatch)
        {
            var strip = new Border
            {
                CornerRadius = new CornerRadius(5),
                Margin = new Thickness(3, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                BorderThickness = new Thickness(1),
                Child = SwatchRow(swatch),
            };
            strip.SetResourceReference(Border.BorderBrushProperty, "MenuLineBrush");

            Grid.SetColumn(strip, 1);
            grid.Children.Add(strip);
        }

        var label = new TextBlock
        {
            Text = entry.Text,
            FontSize = 12.5,
            Margin = new Thickness(9, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        Grid.SetColumn(label, 2);
        grid.Children.Add(label);

        var row = new Border
        {
            Height = 32,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(6, 0, 8, 0),
            Background = Brushes.Transparent,
            Child = grid,
            Cursor = Cursors.Hand,
        };

        row.MouseEnter += (_, _) =>
        {
            row.SetResourceReference(Border.BackgroundProperty, "MenuHoverBrush");
            CancelSub();
        };

        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;

        if (entry.Click is Action action)
        {
            row.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                Close();
                action();
            };
        }

        return row;
    }

    private void QueueSubClose()
    {
        CancelSub();

        _subCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _subCloseTimer.Tick += (_, _) =>
        {
            _subCloseTimer?.Stop();

            // 鼠标又回到主菜单那一行或子菜单里了，就别关
            if (_subAnchor?.IsMouseOver == true)
            {
                return;
            }

            CloseSub();
        };
        _subCloseTimer.Start();
    }

    private void CloseSub()
    {
        if (_sub is not null)
        {
            _sub.IsOpen = false;
            _sub = null;
        }

        if (_subAnchor is not null && !_subAnchor.IsMouseOver)
        {
            _subAnchor.Background = Brushes.Transparent;
        }

        _subAnchor = null;
    }

    // ── 定位 ─────────────────────────────────────────────────────

    /// <summary>把菜单夹进整个桌面（含副屏），靠近底边时向上翻。</summary>
    private static (double Left, double Top) ClampToDesktop(Window host, Point point, double width, double height)
    {
        var matrix = PresentationSource.FromVisual(host)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        Point dip = matrix.Transform(host.PointToScreen(point));

        double left = SystemParameters.VirtualScreenLeft;
        double top = SystemParameters.VirtualScreenTop;
        double right = left + SystemParameters.VirtualScreenWidth;
        double bottom = top + SystemParameters.VirtualScreenHeight;

        const double margin = 8;

        double x = dip.X;
        if (x + width > right - margin)
        {
            x = Math.Max(left + margin, right - margin - width);
        }

        double y = dip.Y;
        if (y + height > bottom - margin)
        {
            y = Math.Max(top + margin, y - height);
        }

        return (x, y);
    }
}

internal static class FluentExtensions
{
    /// <summary>就地配置一下再返回，省掉临时变量。</summary>
    internal static T Also<T>(this T self, Action<T> configure)
    {
        configure(self);
        return self;
    }
}
