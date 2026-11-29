using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using BentoPanel.Cards;
using BentoPanel.Controls;
using BentoPanel.Services;

namespace BentoPanel;

/// <summary>
/// 天气详情窗口：深色沉浸式，点 16 天列表里的某一天弹出。
/// 雨天/雪天有粒子动画（CompositionTarget.Rendering 驱动，关窗即停，不留常驻帧循环）。
/// 固定深色，不跟面板主题走 —— 天气氛围需要深底，浅色下动画会糊。
/// </summary>
internal sealed class WeatherDetailWindow : Window
{
    private const double W = 340;
    private const double H = 560;

    private readonly MainWindow _owner;
    private readonly List<Particle> _drops = [];
    private Canvas? _fxLayer;
    private Overlay? _overlay;
    private Canvas? _overlayCanvas;
    private bool _fxRunning;
    private long _lastTick;

    public WeatherDetailWindow(MainWindow owner, WeatherDay day, WeatherNow now)
    {
        _owner = owner;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        ShowActivated = true;
        Topmost = owner.Topmost;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI, Microsoft YaHei, Segoe UI Emoji");
        Width = W;
        Height = H;

        Content = Build(day, now);

        var (left, top) = ScreenDock.CenterOn(owner, W, H);
        Left = left;
        Top = top;

        // 雨 / 雪 → 粒子动画；晴天、多云、雾 → 静态深底
        bool snow = WeatherService.IsSnow(day.Code);
        if (snow || WeatherService.IsPrecipitating(day.Code))
        {
            Spawn(snow);
        }

        Loaded += (_, _) => StartFx();
        Closing += (_, _) => StopFx();
        Closed += (_, _) => StopFx();
        Closed += (_, _) => Owner = null;
    }

    /// <summary>主窗口关掉时跟着关，别留下孤儿窗口。</summary>
    internal void OnOwnerClosing() => Close();

    /// <summary>
    /// 在详情窗里选完城市：数据由 CityPicker 负责换，这里把自己关掉 ——
    /// 窗口里显示的是旧城市的预报，留在屏幕上就是错的。
    /// </summary>
    private void OnCityPicked() => Close();

    /// <summary>离屏抓自己的内容（截图验证用）：RenderTargetBitmap 渲染 Content 到 PNG。</summary>
    internal void Capture(string path)
    {
        if (Content is not FrameworkElement fe)
        {
            return;
        }

        var rtb = new RenderTargetBitmap(
            (int)Math.Ceiling(fe.ActualWidth),
            (int)Math.Ceiling(fe.ActualHeight),
            96, 96, PixelFormats.Pbgra32);
        rtb.Render(fe);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        encoder.Save(fs);
    }

    // ── 内容 ─────────────────────────────────────────────────────

    private FrameworkElement Build(WeatherDay day, WeatherNow now)
    {
        bool today = day.Date.Date == DateTime.Today;
        double big = today ? now.Temp : day.Max;

        var grid = new Grid();

        // 底层：雨丝/雪花画布
        _fxLayer = new Canvas { IsHitTestVisible = false };
        grid.Children.Add(_fxLayer);

        // 中层：正文
        grid.Children.Add(BuildContent(day, now, today, big));

        // 顶层：右上角关闭
        grid.Children.Add(CloseButton());

        // 城市选择浮层（点顶部城市名弹出）。这里不开新窗口，直接画在本窗口的画布上，
        // 跟主面板同一套 Overlay，动效和落位逻辑都不用再写一遍。
        var scrim = new Border
        {
            CornerRadius = new CornerRadius(24),
            Background = new SolidColorBrush(Color.FromArgb(0x7A, 0, 0, 0)),
            Opacity = 0,
        };

        _overlayCanvas = new Canvas();

        var layer = new Grid { IsHitTestVisible = false };
        layer.Children.Add(scrim);
        layer.Children.Add(_overlayCanvas);
        grid.Children.Add(layer);

        _overlay = new Overlay(layer, scrim, _overlayCanvas);

        var shell = new Border
        {
            CornerRadius = new CornerRadius(24),
            Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x16, 0x26)),
            Child = grid,
        };

        return shell;
    }

    private FrameworkElement BuildContent(WeatherDay day, WeatherNow now, bool today, double big)
    {
        var panel = new StackPanel
        {
            Margin = new Thickness(24, 42, 24, 26),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var cityName = new TextBlock
        {
            Text = now.City,
            FontSize = 15,
            Foreground = White(),
            VerticalAlignment = VerticalAlignment.Center,
        };

        var caret = CityPicker.Caret();
        caret.Stroke = White(0.55);
        caret.Margin = new Thickness(4, 2, 0, 0);

        var cityRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };
        cityRow.Children.Add(cityName);
        cityRow.Children.Add(caret);

        // 顶部城市名同样可点：点开就在本窗口里换，换完这个详情窗直接关掉
        // —— 里面显示的还是旧城市的预报，留着会自相矛盾
        var cityPill = new Border
        {
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(6, 2, 7, 2),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = cityRow,
        };
        cityPill.MouseEnter += (_, _) => cityPill.Background = White(0.12);
        cityPill.MouseLeave += (_, _) => cityPill.Background = Brushes.Transparent;
        cityPill.MouseLeftButtonDown += (_, e) => e.Handled = true;
        cityPill.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            _overlay?.Toggle(cityPill, () => CityPicker.Build(OnCityPicked, _overlay), CityPicker.Width, OverlayMotion.Rise);
        };

        var sep = new TextBlock
        {
            Text = $"· {DayLabel(day.Date)}",
            FontSize = 15,
            Foreground = White(0.55),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 0, 0),
        };

        var city = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        city.Children.Add(cityPill);
        city.Children.Add(sep);
        panel.Children.Add(city);

        var date = new TextBlock
        {
            Text = day.Date.ToString("M 月 d 日"),
            FontSize = 11,
            Foreground = White(0.5),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 5, 0, 0),
        };
        panel.Children.Add(date);

        var temp = new TextBlock
        {
            Text = $"{big:F0}°",
            FontSize = 108,
            FontWeight = FontWeights.Medium,
            LineHeight = 108,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            Foreground = White(),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 22, 0, 0),
        };
        Typography.SetNumeralAlignment(temp, FontNumeralAlignment.Tabular);
        panel.Children.Add(temp);

        var wx = new TextBlock
        {
            Text = day.Text,
            FontSize = 21,
            FontWeight = FontWeights.Medium,
            Foreground = White(),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 10, 0, 0),
        };
        panel.Children.Add(wx);

        var range = new TextBlock
        {
            Text = today
                ? $"最高 {day.Max:F0}° · 最低 {day.Min:F0}°"
                : $"最高 {day.Max:F0}° · 最低 {day.Min:F0}°",
            FontSize = 13,
            Foreground = White(0.62),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 8, 0, 0),
        };
        panel.Children.Add(range);

        // 只有"今天"有逐小时降水数据，才画降水卡
        if (today && now.HourlyPrecip.Count > 0)
        {
            panel.Children.Add(PrecipCard(now.HourlyPrecip));
        }
        else if (!today)
        {
            var pop = new TextBlock
            {
                Text = $"降水概率 {day.Pop}%",
                FontSize = 12,
                Foreground = White(0.55),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 22, 0, 0),
            };
            panel.Children.Add(pop);
        }

        return panel;
    }

    private FrameworkElement PrecipCard(IReadOnlyList<int> precip)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(14),
            Background = White(0.06),
            Padding = new Thickness(16, 12, 16, 12),
            Margin = new Thickness(0, 30, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };

        var stack = new StackPanel();

        int nowPop = precip.Count > 0 ? precip[0] : 0;
        string desc = nowPop >= 60 ? "降水概率较高，出门记得带伞"
            : nowPop >= 30 ? "可能有零星降水"
            : "降水概率低";

        var title = new TextBlock
        {
            Text = $"{desc} · {nowPop}%",
            FontSize = 12,
            Foreground = White(0.92),
        };
        stack.Children.Add(title);

        // 未来 6 小时降水概率柱状图
        var bars = new Grid { Height = 44, Margin = new Thickness(0, 12, 0, 0) };
        for (int i = 0; i < precip.Count; i++)
        {
            bars.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        for (int i = 0; i < precip.Count; i++)
        {
            double p = Math.Clamp(precip[i], 0, 100);
            double h = Math.Max(3, 44 * p / 100.0);
            var bar = new Border
            {
                CornerRadius = new CornerRadius(2),
                Background = RainBlue(),
                Height = h,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, i == precip.Count - 1 ? 0 : 5, 0),
            };
            Grid.SetColumn(bar, i);
            bars.Children.Add(bar);
        }

        stack.Children.Add(bars);

        var axis = new Grid { Margin = new Thickness(0, 7, 0, 0) };
        axis.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        axis.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var now = new TextBlock { Text = "现在", FontSize = 10, Foreground = White(0.45) };
        var later = new TextBlock
        {
            Text = $"+{precip.Count} 小时",
            FontSize = 10,
            Foreground = White(0.45),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        Grid.SetColumn(later, 1);
        axis.Children.Add(now);
        axis.Children.Add(later);
        stack.Children.Add(axis);

        card.Child = stack;
        return card;
    }

    private FrameworkElement CloseButton()
    {
        var close = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(14),
            Background = White(0.12),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 16, 16, 0),
            Cursor = System.Windows.Input.Cursors.Hand,
        };

        var glyph = new BentoPanel.Controls.Icon(BentoPanel.Controls.IconKind.Close, 13)
        {
            Foreground = White(0.85),
        };
        close.Child = glyph;

        close.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            Close();
        };

        return close;
    }

    // ── 天气粒子动画 ─────────────────────────────────────────────

    private sealed class Particle
    {
        public required Shape Shape { get; init; }
        public double Speed;
        public double Drift;
        public double Phase;
    }

    private void Spawn(bool snow)
    {
        if (_fxLayer is null)
        {
            return;
        }

        var rnd = new Random();
        int count = snow ? 42 : 56;

        for (int i = 0; i < count; i++)
        {
            double x = rnd.NextDouble() * W;
            double y = rnd.NextDouble() * H;

            if (snow)
            {
                double r = 1.0 + rnd.NextDouble() * 1.8;
                var e = new Ellipse
                {
                    Width = r * 2,
                    Height = r * 2,
                    Fill = White(0.25 + rnd.NextDouble() * 0.35),
                };
                Canvas.SetLeft(e, x);
                Canvas.SetTop(e, y);
                _fxLayer.Children.Add(e);
                _drops.Add(new Particle
                {
                    Shape = e,
                    Speed = 1.0 + rnd.NextDouble() * 2.0,
                    Drift = 0.4 + rnd.NextDouble() * 0.8,
                    Phase = rnd.NextDouble() * Math.PI * 2,
                });
            }
            else
            {
                double len = 14 + rnd.NextDouble() * 18;
                double tilt = 6 + rnd.NextDouble() * 3;
                var line = new Line
                {
                    X1 = x,
                    Y1 = y,
                    X2 = x - tilt,
                    Y2 = y + len,
                    Stroke = White(0.15 + rnd.NextDouble() * 0.35),
                    StrokeThickness = 1.0 + rnd.NextDouble() * 0.6,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                };
                _fxLayer.Children.Add(line);
                _drops.Add(new Particle { Shape = line, Speed = 6.0 + rnd.NextDouble() * 6.0 });
            }
        }
    }

    private void StartFx()
    {
        if (_fxRunning || _drops.Count == 0)
        {
            return;
        }

        _fxRunning = true;
        _lastTick = 0;
        CompositionTarget.Rendering += OnRendering;
    }

    private void StopFx()
    {
        if (!_fxRunning)
        {
            return;
        }

        _fxRunning = false;
        CompositionTarget.Rendering -= OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (!IsVisible)
        {
            return;
        }

        long tick = Environment.TickCount64;
        double dt = _lastTick == 0 ? 1.0 : Math.Min(50, tick - _lastTick) / 16.0;
        _lastTick = tick;

        foreach (var d in _drops)
        {
            if (d.Shape is Line line)
            {
                double y = line.Y1 + d.Speed * dt;
                if (y > H + 40)
                {
                    y = -40;
                }

                double dy = y - line.Y1;
                line.Y1 = y;
                line.Y2 += dy;
            }
            else if (d.Shape is Ellipse ell)
            {
                double y = Canvas.GetTop(ell) + d.Speed * dt;
                if (y > H + 10)
                {
                    y = -10;
                }

                double x = Canvas.GetLeft(ell)
                    + Math.Sin(tick / 320.0 + d.Phase) * d.Drift * dt;
                Canvas.SetTop(ell, y);
                Canvas.SetLeft(ell, x);
            }
        }
    }

    // ── 零件 ─────────────────────────────────────────────────────

    private static string DayLabel(DateTime d)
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

    private static SolidColorBrush White(double a = 1.0) =>
        new(Color.FromArgb((byte)Math.Round(a * 255), 255, 255, 255));

    private static SolidColorBrush RainBlue() =>
        new(Color.FromRgb(120, 170, 255));
}
