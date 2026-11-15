using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using BentoPanel.Board;
using BentoPanel.Cards;
using BentoPanel.Controls;
using BentoPanel.Services;
using BentoPanel.State;
using ShapeRect = System.Windows.Shapes.Rectangle;

namespace BentoPanel;

public partial class MainWindow : Window
{
    /// <summary>卡片工厂是静态的、拿不到窗口实例，走这个入口（卡片管理、天气详情都用它）。</summary>
    internal static MainWindow? Current { get; private set; }

    private readonly bool _headless;
    private readonly AppState _state;
    private readonly Overlay _overlay;
    private readonly Dictionary<string, CardInstance> _instances = [];
    private CardManagerWindow? _cardManager;
    private OpacityWindow? _opacityWindow;
    private WeatherDetailWindow? _weatherDetail;
    private Placement[] _placements = [];
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromMilliseconds(1700) };

    private System.Windows.Interop.HwndSource? _hwnd;
    private const int HotkeyId = 0x4245; // "BE"

    // ── 编辑模式 / 拖拽排序 ──────────────────────────────────────
    private bool _editing;
    private string? _dragId;
    private Point _dragStart;
    private double _dragOriginLeft;
    private double _dragOriginTop;
    private bool _dragMoved;

    public MainWindow(bool headless, AppState state)
    {
        _headless = headless;
        _state = state;
        Layout.Mode = state.Compact ? Density.Compact : Density.Normal;

        InitializeComponent();

        Current = this;

        if (headless)
        {
            // 自检时窗口挪到屏幕外：不抢焦点、不闪、不需要人看着
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -30000;
            Top = -30000;
            ShowActivated = false;
        }

        Loaded += OnLoaded;
        Closing += (_, _) =>
        {
            if (_headless)
            {
                return;
            }

            if (_hwnd is not null)
            {
                NativeHotkey.Unregister(_hwnd.Handle, HotkeyId);
                _hwnd.RemoveHook(HotkeyHook);
                _hwnd = null;
            }

            _cardManager?.OnOwnerClosing();
            _opacityWindow?.OnOwnerClosing();
            _weatherDetail?.OnOwnerClosing();
            Persist();
        };

        _tick.Tick += (_, _) => UpdateCards();
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            FadeToast(0);
        };

        PreviewKeyDown += OnKeyDown;
        PreviewMouseMove += OnPreviewMouseMove;
        PreviewMouseLeftButtonUp += OnPreviewMouseLeftButtonUp;

        Root.MouseLeftButtonDown += OnDrag;
        Root.MouseRightButtonUp += OnRightClick;

        // 浮层画在面板自己的画布上，不开第二个窗口
        // 注意 layer 传的是 OverlayLayer 而不是 Root：显隐要作用在这一层上
        _overlay = new Overlay(OverlayLayer, Scrim, OverlayCanvas);
        Overlay.Current = _overlay;
    }

    internal AppState State => _state;

    internal IReadOnlyList<FrameworkElement> CardsOnBoard =>
        [.. Board.Children.OfType<FrameworkElement>()];

    internal bool Editing => _editing;

    internal int EditFrameCount => EditLayer.Children.Count;

    // ── 启动 ─────────────────────────────────────────────────────

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _state.SyncOrder(Registry.Installed.Select(c => c.Id));

        if (!_headless)
        {
            Topmost = _state.Topmost;
        }

        BuildBoard();

        if (!_headless)
        {
            RestorePosition();
            InstallHotkey();
            _tick.Start();
        }

        UpdateCards();
    }

    /// <summary>Ctrl+Alt+B：取消置顶之后还能把面板叫回来。</summary>
    private void InstallHotkey()
    {
        try
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            _hwnd = System.Windows.Interop.HwndSource.FromHwnd(handle);
            _hwnd?.AddHook(HotkeyHook);
            NativeHotkey.Register(handle, HotkeyId, NativeHotkey.ModControl | NativeHotkey.ModAlt, NativeHotkey.VkB);
        }
        catch (Exception)
        {
            // 热键注册不上不影响面板本身能用
        }
    }

    private IntPtr HotkeyHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != NativeHotkey.WmHotkey || wParam.ToInt32() != HotkeyId)
        {
            return IntPtr.Zero;
        }

        handled = true;

        if (!Topmost)
        {
            Topmost = true;
            _state.Topmost = true;
            Persist();
        }

        Activate();
        ShowToast("始终置顶：开");
        return IntPtr.Zero;
    }

    private CardDefinition[] VisibleDefs() => Registry.Installed
        .Where(d => _state.IsVisible(d.Id))
        .OrderBy(d => _state.Order.IndexOf(d.Id))
        .ToArray();

    /// <summary>按"最矮列优先"重新落位；关掉的卡从画布上摘掉，实例留着。</summary>
    private void BuildBoard(string? floating = null)
    {
        var visible = VisibleDefs();
        var (placements, rows) = Layout.Pack(visible, _state.Pins);

        _placements = placements;

        var keep = new HashSet<FrameworkElement>();
        bool animate = !_headless;

        foreach (var p in placements)
        {
            var def = Registry.Find(p.Id);
            if (def is null)
            {
                continue;
            }

            var view = Instance(def).View;
            view.Tag = p.Id;   // 浮层锚点、自检都靠它认卡
            if (!Board.Children.Contains(view))
            {
                Board.Children.Add(view);
            }

            view.Width = Layout.CardWidth(p.Cols);
            view.Height = Layout.CardHeight(p.Rows);

            if (p.Id == floating)
            {
                // 正被拖着的卡不归位，跟着鼠标走；层级压到最上
                Panel.SetZIndex(view, 999);
            }
            else
            {
                Panel.SetZIndex(view, 0);
                MoveTo(view, Layout.CardLeft(p.Col), Layout.CardTop(p.Row), animate);
            }

            keep.Add(view);
        }

        foreach (var stale in Board.Children.OfType<FrameworkElement>().Where(v => !keep.Contains(v)).ToArray())
        {
            Board.Children.Remove(stale);
        }

        Height = Layout.PanelHeight(Math.Max(1, rows));

        if (_editing)
        {
            BuildEditLayer(placements);
        }
        else
        {
            EditLayer.Children.Clear();
        }
    }

    private CardInstance Instance(CardDefinition def)
    {
        if (!_instances.TryGetValue(def.Id, out var instance))
        {
            instance = def.Create();
            _instances[def.Id] = instance;
        }

        return instance;
    }

    /// <summary>把卡片挪到指定位置；animate 时用 150ms 缓动，其他卡"让位"才看得出来。</summary>
    private static void MoveTo(FrameworkElement view, double left, double top, bool animate)
    {
        double fromLeft = Canvas.GetLeft(view);
        double fromTop = Canvas.GetTop(view);

        if (double.IsNaN(fromLeft))
        {
            fromLeft = left;
        }

        if (double.IsNaN(fromTop))
        {
            fromTop = top;
        }

        // 必须先把上一轮的动画摘掉，否则设置基值会被动画按住不生效
        view.BeginAnimation(Canvas.LeftProperty, null);
        view.BeginAnimation(Canvas.TopProperty, null);
        Canvas.SetLeft(view, left);
        Canvas.SetTop(view, top);

        if (!animate || (Math.Abs(fromLeft - left) < 0.5 && Math.Abs(fromTop - top) < 0.5))
        {
            return;
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var duration = TimeSpan.FromMilliseconds(150);

        view.BeginAnimation(Canvas.LeftProperty,
            new DoubleAnimation(fromLeft, left, duration) { EasingFunction = ease });
        view.BeginAnimation(Canvas.TopProperty,
            new DoubleAnimation(fromTop, top, duration) { EasingFunction = ease });
    }

    /// <summary>拖拽时直接钉住位置，不走动画。</summary>
    private static void Pin(FrameworkElement view, double left, double top)
    {
        view.BeginAnimation(Canvas.LeftProperty, null);
        view.BeginAnimation(Canvas.TopProperty, null);
        Canvas.SetLeft(view, left);
        Canvas.SetTop(view, top);
    }

    private void UpdateCards()
    {
        Sampler.Tick();

        foreach (var def in Registry.Installed)
        {
            if (!_state.IsVisible(def.Id) || !_instances.TryGetValue(def.Id, out var instance))
            {
                continue;
            }

            try
            {
                instance.Update?.Invoke();
            }
            catch (Exception)
            {
                // 一张卡读失败不能拖垮整块面板
            }
        }
    }

    // ── 编辑模式 ─────────────────────────────────────────────────

    internal void SetEditing(bool on)
    {
        if (_editing == on)
        {
            return;
        }

        _editing = on;
        EditLayer.IsHitTestVisible = on;

        if (on)
        {
            BuildBoard();
            ShowToast("拖动卡片调整顺序 · Esc 退出");
        }
        else
        {
            EndDrag();
            EditLayer.Children.Clear();

            // 卡片上可能还挂着拖拽时的阴影
            foreach (var view in Board.Children.OfType<FrameworkElement>())
            {
                view.Effect = null;
                view.Opacity = 1;
                Panel.SetZIndex(view, 0);
            }

            ShowToast("版面已保存");
        }
    }

    private void BuildEditLayer(Placement[] placements)
    {
        EditLayer.Children.Clear();

        foreach (var p in placements)
        {
            if (!_instances.TryGetValue(p.Id, out var instance))
            {
                continue;
            }

            var frame = new ShapeRect
            {
                Width = Layout.CardWidth(p.Cols),
                Height = Layout.CardHeight(p.Rows),
                RadiusX = 17,
                RadiusY = 17,
                StrokeThickness = 1.6,
                StrokeDashArray = [4, 3],
                StrokeDashCap = PenLineCap.Round,
                Fill = Brushes.Transparent,   // 透明填充才吃得到鼠标
                Tag = p.Id,
                Cursor = Cursors.SizeAll,
            };
            frame.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "AccentBrush");

            if (p.Id == _dragId)
            {
                // 正在拖：框跟着卡片走，不要归位
                Canvas.SetLeft(frame, Canvas.GetLeft(instance.View));
                Canvas.SetTop(frame, Canvas.GetTop(instance.View));
                Panel.SetZIndex(frame, 100);
            }
            else
            {
                Canvas.SetLeft(frame, Layout.CardLeft(p.Col));
                Canvas.SetTop(frame, Layout.CardTop(p.Row));
            }

            frame.MouseLeftButtonDown += OnFrameDown;
            EditLayer.Children.Add(frame);
        }
    }

    private ShapeRect? FrameOf(string id) =>
        EditLayer.Children.OfType<ShapeRect>().FirstOrDefault(r => r.Tag is string s && s == id);

    private void OnFrameDown(object sender, MouseButtonEventArgs e)
    {
        if (!_editing || sender is not ShapeRect frame || frame.Tag is not string id)
        {
            return;
        }

        e.Handled = true;

        if (!_instances.TryGetValue(id, out var instance))
        {
            return;
        }

        _dragId = id;
        _dragMoved = false;
        _dragStart = e.GetPosition(Board);
        _dragOriginLeft = Canvas.GetLeft(instance.View);
        _dragOriginTop = Canvas.GetTop(instance.View);

        if (double.IsNaN(_dragOriginLeft) || double.IsNaN(_dragOriginTop))
        {
            _dragId = null;
            return;
        }

        Panel.SetZIndex(instance.View, 999);
        instance.View.Effect = new DropShadowEffect
        {
            BlurRadius = 26,
            ShadowDepth = 8,
            Direction = 270,
            Opacity = 0.18,
            Color = Colors.Black,
        };

        // 捕获挂在窗口上：拖拽过程中会整层重建虚线框，抓在框上会丢捕获
        Mouse.Capture(this, CaptureMode.Element);
    }

    private void OnPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragId is null || !_instances.TryGetValue(_dragId, out var instance))
        {
            return;
        }

        var point = e.GetPosition(Board);
        double dx = point.X - _dragStart.X;
        double dy = point.Y - _dragStart.Y;

        if (!_dragMoved && Math.Abs(dx) < 3 && Math.Abs(dy) < 3)
        {
            return;
        }

        _dragMoved = true;

        double left = _dragOriginLeft + dx;
        double top = _dragOriginTop + dy;

        Pin(instance.View, left, top);

        var frame = FrameOf(_dragId);
        if (frame is not null)
        {
            Canvas.SetLeft(frame, left);
            Canvas.SetTop(frame, top);
        }

        Reorder(_dragId, left, top);
    }

    private void OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragId is not null)
        {
            EndDrag();
        }
    }

    private void EndDrag()
    {
        if (_dragId is null)
        {
            return;
        }

        string id = _dragId;
        _dragId = null;

        if (_instances.TryGetValue(id, out var instance))
        {
            instance.View.Effect = null;
        }

        Mouse.Capture(null);

        // 全部归位：被拖的卡也吸附到最终格子
        BuildBoard();
        Persist();
    }

    /// <summary>
    /// 拖到哪一格就钉到哪一格。之前是"算出插入到第几位再重排"，可是自动排永远往最矮最左的地方塞，
    /// 顺序怎么调都出不了左列 —— 所以从左边永远拖不到右边。现在直接记 (列, 行)，其余卡自动让位。
    /// </summary>
    private void Reorder(string movingId, double left, double top)
    {
        var def = Registry.Find(movingId);
        if (def is null)
        {
            return;
        }

        var (col, row) = Layout.CellAt(left, top, def.Cols);

        // 别让卡片把面板越拖越长：行号最多到当前版面的最后一行
        int lastRow = _placements.Length == 0 ? 0 : _placements.Max(p => p.Row + p.Rows) - 1;
        row = Math.Min(row, Math.Max(0, lastRow));

        if (_state.Pins.TryGetValue(movingId, out var old) && old.Col == col && old.Row == row)
        {
            return;
        }

        _state.Pins[movingId] = new CardPos { Col = col, Row = row };
        BuildBoard(movingId);
    }

    // ── 密度 / 主题 ──────────────────────────────────────────────

    internal void SetCompact(bool compact)
    {
        Layout.Mode = compact ? Density.Compact : Density.Normal;
        _state.Compact = compact;

        // 卡片内边距是建卡时读的，密度一变就得把实例重建一遍
        Board.Children.Clear();
        _instances.Clear();

        BuildBoard();
        UpdateCards();
        Persist();
        ShowToast(compact ? "已切到紧凑模式" : "已恢复正常间距");
    }

    internal void SwitchTheme(string key)
    {
        Themes.Apply(key);
        _state.Theme = key;
        Persist();
    }

    // ── 轻提示 ───────────────────────────────────────────────────

    private void ShowToast(string text)
    {
        if (_headless)
        {
            return;
        }

        ToastText.Text = text;
        FadeToast(1);
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void FadeToast(double to)
    {
        var animation = new DoubleAnimation(to, TimeSpan.FromMilliseconds(to > 0 ? 120 : 320))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };

        Toast.BeginAnimation(OpacityProperty, animation);
    }

    // ── 窗口位置 ─────────────────────────────────────────────────

    private void RestorePosition()
    {
        double w = Width;
        double h = Height;

        if (_state.Left is double left && _state.Top is double top && IsOnScreen(left, top, w, h))
        {
            Left = left;
            Top = top;
            return;
        }

        var wa = SystemParameters.WorkArea;
        Left = Math.Max(wa.Left + 16, wa.Right - w - 32);
        Top = wa.Top + 40;
    }

    private static bool IsOnScreen(double left, double top, double width, double height)
    {
        double vLeft = SystemParameters.VirtualScreenLeft;
        double vTop = SystemParameters.VirtualScreenTop;
        double vRight = vLeft + SystemParameters.VirtualScreenWidth;
        double vBottom = vTop + SystemParameters.VirtualScreenHeight;

        return left + width > vLeft + 40
            && left < vRight - 40
            && top + height > vTop + 40
            && top < vBottom - 40;
    }

    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        // 浮层 / 菜单开着时绝不能 DragMove：它是模态循环，会把浮层横条的
        // MouseMove / MouseUp 全部吞掉，亮度音量就永远写不进硬件（真机 bug 的根因）
        if (_headless || _editing || _overlay.IsOpen || e.ButtonState != MouseButtonState.Pressed)
        {
            return;
        }

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // 鼠标已抬起
        }
    }

    // ── 操作 ─────────────────────────────────────────────────────

    internal void ToggleCard(string id)
    {
        _state.SetVisible(id, !_state.IsVisible(id));
        BuildBoard();
        UpdateCards();
        Persist();
    }

    private void Persist()
    {
        if (!_headless)
        {
            _state.Left = Left;
            _state.Top = Top;
        }

        Store.Save(_state);
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        // Esc 的优先级：菜单 → 浮层 → 退出编辑模式
        if (e.Key == Key.Escape)
        {
            if (AppMenu.HandleEscape() || _overlay.HandleEscape())
            {
                e.Handled = true;
                return;
            }

            if (_editing)
            {
                SetEditing(false);
                e.Handled = true;
            }

            return;
        }

        if (e.Key == Key.F5)
        {
            UpdateCards();
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers != ModifierKeys.Control)
        {
            return;
        }

        if (e.Key == Key.E)
        {
            SetEditing(!_editing);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.M)
        {
            SetCompact(!_state.Compact);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.OemComma)
        {
            OpenCardManager();
            e.Handled = true;
            return;
        }

        int index = e.Key switch
        {
            Key.D0 => 9,
            >= Key.D1 and <= Key.D9 => e.Key - Key.D1,
            _ => -1,
        };

        if (index >= 0 && index < Themes.All.Length)
        {
            SwitchTheme(Themes.All[index].Key);
            e.Handled = true;
        }
    }

    // ── 右键菜单 ─────────────────────────────────────────────────

    private void OnRightClick(object sender, MouseButtonEventArgs e)
    {
        if (_headless || _editing)
        {
            return;
        }

        e.Handled = true;
        AppMenu.Show(this, e.GetPosition(this), BuildEntries());
    }

    /// <summary>8 个主项，三组分隔：视图 → 内容 → 系统。跟定尺稿一一对应。</summary>
    private MenuEntry[] BuildEntries() =>
    [
        new()
        {
            Text = "编辑版面",
            Icon = IconKind.Win,
            Shortcut = "Ctrl+E",
            Checkable = true,
            Checked = _editing,
            Click = () => SetEditing(!_editing),
        },
        new()
        {
            Text = "紧凑模式",
            Icon = IconKind.Layers,
            Shortcut = "Ctrl+M",
            Checkable = true,
            Checked = _state.Compact,
            Click = () => SetCompact(!_state.Compact),
        },
        MenuEntry.Separator,
        new()
        {
            Text = "卡片管理…",
            Icon = IconKind.Card,
            Shortcut = "Ctrl+,",
            Click = OpenCardManager,
        },
        new()
        {
            Text = "主题",
            Icon = IconKind.Contrast,
            Submenu = BuildThemeEntries,
        },
        new()
        {
            Text = "毛玻璃透明度…",
            Icon = IconKind.Contrast,
            Click = OpenOpacityPanel,
        },
        MenuEntry.Separator,
        new()
        {
            Text = "开机自启",
            Icon = IconKind.Bolt,
            Checkable = true,
            Checked = AutoStart.IsEnabled,
            Click = ToggleAutoStart,
        },
        new()
        {
            Text = "始终置顶",
            Icon = IconKind.Pin,
            Checkable = true,
            Checked = Topmost,
            Click = ToggleTopmost,
        },
        MenuEntry.Separator,
        new()
        {
            Text = "退出",
            Icon = IconKind.Power,
            Danger = true,
            Click = Quit,
        },
    ];

    private MenuEntry[] BuildThemeEntries() =>
    [
        .. Themes.All.Select(palette => new MenuEntry
        {
            Text = palette.Name,
            Checkable = true,
            Checked = palette.Key == _state.Theme,
            Swatch = [palette.Board, palette.Card, palette.Accent],
            Click = () => SwitchTheme(palette.Key),
        }),
    ];

    // ── 动作 ─────────────────────────────────────────────────────

    /// <summary>卡片管理：独立窗口，停靠到屏幕最右侧壁纸空白区，不再盖住看板。</summary>
    internal void OpenCardManager()
    {
        if (_cardManager is not null)
        {
            // 已经开着：重新激活，别叠两个
            _cardManager.Activate();
            return;
        }

        _cardManager = new CardManagerWindow(this, _state.IsVisible, ToggleCard);
        _cardManager.Closed += (_, _) => _cardManager = null;
        _cardManager.Show();
    }

    /// <summary>毛玻璃透明度调节：独立窗口，停靠在看板正下方，拖动实时预览，松手写回存档。</summary>
    private void OpenOpacityPanel()
    {
        if (_opacityWindow is not null)
        {
            _opacityWindow.Activate();
            return;
        }

        _opacityWindow = new OpacityWindow(this, opacity =>
        {
            _state.Opacity = opacity;
            Persist();
        });
        _opacityWindow.Closed += (_, _) => _opacityWindow = null;
        _opacityWindow.Show();
    }

    internal void OpenOpacityPanelForTest() => OpenOpacityPanel();

    internal void OpenCardManagerForTest() => OpenCardManager();

    /// <summary>点 16 天列表里的某一天，弹天气详情窗口。</summary>
    internal void OpenWeatherDetail(WeatherDay day)
    {
        if (Feeds.Weather is null)
        {
            return;
        }

        _weatherDetail?.Close();
        _weatherDetail = new WeatherDetailWindow(this, day, Feeds.Weather);
        _weatherDetail.Closed += (_, _) => _weatherDetail = null;
        _weatherDetail.Show();
    }

    /// <summary>--weather 测试：用雨天样本打开详情窗口，验证雨丝动画。</summary>
    internal void OpenWeatherDetailForTest()
    {
        Feeds.SeedSample();
        var day = new WeatherDay(DateTime.Today, 61, 29, 21, 80); // code 61 = 雨
        OpenWeatherDetail(day);
    }

    /// <summary>--flyweather 测试：用样本数据打开 16 天预报浮层，验证列表布局。</summary>
    internal bool OpenWeatherPanelForTest()
    {
        Feeds.SeedSample();
        var anchor = Board.Children.OfType<FrameworkElement>()
            .FirstOrDefault(v => v.Tag as string == "weather");

        if (anchor is null)
        {
            return false;
        }

        _overlay.Show(anchor, Controls.Flyouts.WeatherPanel, Controls.Flyouts.Width, Controls.OverlayMotion.Rise);
        return true;
    }

    /// <summary>--weather 测试：抓详情窗口内容到 PNG。</summary>
    internal void CaptureWeatherDetail(string path) => _weatherDetail?.Capture(path);

    private void ToggleAutoStart()
    {
        if (!AutoStart.Set(!AutoStart.IsEnabled))
        {
            MessageBox.Show(this, "写注册表失败，可能被安全软件拦了。", "BentoPanel",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ToggleTopmost()
    {
        Topmost = !Topmost;
        _state.Topmost = Topmost;
        Persist();

        ShowToast(Topmost ? "始终置顶：开" : "已取消置顶 · Ctrl+Alt+B 唤回");
    }

    private void Quit()
    {
        Persist();
        Application.Current.Shutdown();
    }

    // ── 自检用 ───────────────────────────────────────────────────

    internal void ApplyThemeForTest(string key) => Themes.Apply(key);

    internal void UpdateCardsForTest() => UpdateCards();

    internal void StartTickForTest() => _tick.Start();

    /// <summary>自检用：当前有没有浮层开着。</summary>
    internal bool OverlayOpen => _overlay.IsOpen;

    /// <summary>自检用：当前按下空白处会不会触发窗口拖动（浮层或菜单开着必须是 false）。</summary>
    internal bool WindowDragEnabledForTest => !_headless && !_editing && !_overlay.IsOpen;

    /// <summary>自检用：收起浮层（不然它会被后面几张截图一起拍进去）。</summary>
    internal void CloseOverlayForTest() => _overlay.Hide();

    /// <summary>自检用：浮层落点（相对面板）。</summary>
    internal Rect OverlayBounds => _overlay.ShellBounds;

    /// <summary>自检用：浮层挂在哪张卡上（brightness / volume / null=面板本身）。</summary>
    internal string? OverlayAnchorForTest => _overlay.AnchorTag;

    /// <summary>自检用：右键菜单的主项数量（不含分隔）。</summary>
    internal int MenuEntryCountForTest => BuildEntries().Count(e => e.Text.Length > 0);

    /// <summary>自检用：主题子菜单项数。</summary>
    internal int ThemeEntryCountForTest => BuildThemeEntries().Length;

    /// <summary>冒烟用：在面板中部弹出右键菜单（真实屏幕截图用，Popup 截不进 RenderTargetBitmap）。</summary>
    internal void OpenMenuForTest() => AppMenu.Show(this, new Point(250, 320), BuildEntries());

    /// <summary>冒烟用：把主题子菜单也弹出来。</summary>
    internal void OpenSubmenuForTest() => AppMenu.Active?.OpenFirstSubmenuForTest();

    /// <summary>自检用：果冻动画跑完之后的缩放值。</summary>
    internal double OverlayScaleAfterAnimation()
    {
        // 动画由渲染时钟驱动，Sleep 是推不动的，得泵消息
        var until = DateTime.UtcNow.AddMilliseconds(460);
        while (DateTime.UtcNow < until)
        {
            App.Pump();
            Thread.Sleep(12);
        }

        return _overlay.ShellScale;
    }

    /// <summary>自检用：当前浮层的动效类型。</summary>
    internal string OverlayMotionForTest => _overlay.MotionName;

    /// <summary>自检用：浮层画布（音量条这类 FlyoutBar 就挂在这棵视觉树里）。</summary>
    internal System.Windows.Controls.Canvas OverlayCanvasForTest => OverlayCanvas;

    /// <summary>自检用：打开亮度浮层（锚点是亮度卡）。</summary>
    internal bool OpenBrightnessForTest()
    {
        var anchor = Board.Children.OfType<FrameworkElement>()
            .FirstOrDefault(v => v.Tag as string == "brightness");

        if (anchor is null)
        {
            return false;
        }

        _overlay.Show(anchor, Controls.Flyouts.BrightnessPanel, Controls.Flyouts.Width);
        return true;
    }

    /// <summary>自检用：跑一遍"从底部升到中间"的动效（代办用的就是这条）。</summary>
    internal bool OpenRiseForTest()
    {
        var anchor = Board.Children.OfType<FrameworkElement>()
            .FirstOrDefault(v => v.Tag as string == "todo");

        if (anchor is null)
        {
            return false;
        }

        _overlay.Show(anchor, () => new Border
        {
            Width = 236,
            Height = 140,
            CornerRadius = new CornerRadius(12),
            Background = (System.Windows.Media.Brush)Application.Current.Resources["SunkenBrush"],
        }, 268, OverlayMotion.Rise);

        return true;
    }

    /// <summary>自检用：打开音量浮层（锚点是音量卡）。</summary>
    internal bool OpenVolumeForTest()
    {
        var anchor = Board.Children.OfType<FrameworkElement>()
            .FirstOrDefault(v => v.Tag as string == "volume");

        if (anchor is null)
        {
            return false;
        }

        _overlay.Show(anchor, () => Controls.Flyouts.VolumePanel(), Controls.Flyouts.Width);
        return true;
    }

    /// <summary>自检用：模拟一次"把某张卡拖到第 target 个可见位置"。</summary>
    internal (int Col, int Row) CellOfForTest(string id) =>
        _placements.FirstOrDefault(p => p.Id == id) is { } p ? (p.Col, p.Row) : (-1, -1);

    /// <summary>自检用：把某张卡钉到指定格，返回位置是否真的变了。</summary>
    internal bool DragCardForTest(string id, int col, int row)
    {
        if (Registry.Find(id) is null || !_state.IsVisible(id))
        {
            return false;
        }

        var before = CellOfForTest(id);
        _state.Pins[id] = new CardPos { Col = col, Row = row };
        BuildBoard();
        return CellOfForTest(id) != before;
    }

    /// <summary>自检用：走真实拖拽那条路（格子计算 → Reorder → 重排），只是不灌鼠标事件。</summary>
    internal bool DragToCellForTest(string id, int col, int row)
    {
        var def = Registry.Find(id);
        if (def is null || !_state.IsVisible(id))
        {
            return false;
        }

        var before = CellOfForTest(id);
        Reorder(id, Layout.CardLeft(col), Layout.CardTop(row));

        // 松手：Reorder 期间被拖的卡是"浮"着的（跟着鼠标走），松手才吸附回格子
        BuildBoard();
        return CellOfForTest(id) != before;
    }

    /// <summary>自检用：清掉所有钉住的位置，回到全自动排布。</summary>
    internal void ClearPinsForTest()
    {
        _state.Pins.Clear();
        BuildBoard();
    }

    internal void Capture(string path, double scale = 1.5)
    {
        UpdateLayout();

        int width = (int)Math.Round(Width * scale);
        int height = (int)Math.Round(Height * scale);
        var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(this);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    /// <summary>
    /// 真实抓屏：用 CopyFromScreen 抓窗口所在物理屏幕区域（DWM 实际合成结果）。
    /// RenderTargetBitmap 是离屏渲染，之前证明它跟真机合成有出入（DrawRoundedRectangle
    /// 圆角在 RTB 是半圆、真机是方角），验证圆角形态必须走这条路。
    /// </summary>
    internal void CaptureScreen(string path)
    {
        UpdateLayout();

        // 拿到窗口在物理屏幕上的实际矩形（含 DPI 换算）
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        System.Windows.Interop.HwndSource? src = System.Windows.Interop.HwndSource.FromHwnd(hwnd);
        double dpi = src?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;

        int left = (int)Math.Round(Left * dpi);
        int top = (int)Math.Round(Top * dpi);
        int w = (int)Math.Round(ActualWidth * dpi);
        int h = (int)Math.Round(ActualHeight * dpi);

        using var bmp = new System.Drawing.Bitmap(w, h);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            g.CopyFromScreen(left, top, 0, 0, new System.Drawing.Size(w, h));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }
}

/// <summary>Ctrl+Alt+B 全局热键。取消置顶之后靠它把面板叫回来。</summary>
internal static class NativeHotkey
{
    internal const int WmHotkey = 0x0312;
    internal const uint ModAlt = 0x0001;
    internal const uint ModControl = 0x0002;
    internal const uint VkB = 0x42;

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    internal static void Register(IntPtr hwnd, int id, uint modifiers, uint key) =>
        RegisterHotKey(hwnd, id, modifiers, key);

    internal static void Unregister(IntPtr hwnd, int id) => UnregisterHotKey(hwnd, id);
}
