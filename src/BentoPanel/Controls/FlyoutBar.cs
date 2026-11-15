using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BentoPanel.Controls;

/// <summary>
/// 浮层里的横向胶囊条。轨道和填充都是真正的 Border（视觉树元素），
/// 不再用 DrawingContext 自绘 —— 硬件渲染路径上 DrawRoundedRectangle 的
/// "半径恰好等于高度一半"会画成小圆角竖边（RenderTargetBitmap 离屏却是半圆，
/// 自检绿、真机丑），Border 的圆角没有这个问题。
/// 填充宽度最小 = 条高：任何百分比下两端都是完整半圆，低百分比也不再出现
/// "孤零零一颗白球"的奇怪形态。
/// 拖动只发 Scrub，松手才发 Commit；点一下没拖动发 Tap（音量条用它当静音开关）。
/// </summary>
internal sealed class FlyoutBar : Grid
{
    public const double BarHeight = 40;

    private readonly double _barHeight;

    private readonly Border _track;

    private readonly Border _fill;

    private bool _dragging;
    private bool _moved;
    private double _dragStartX;
    private bool _muted;
    private string _fillBrushKey = "SliderFillBrush";

    public FlyoutBar() : this(BarHeight)
    {
    }

    /// <summary>指定条高（默认 40，麦克风弹窗里用 14 的细条）。圆角随条高自适应。</summary>
    public FlyoutBar(double barHeight)
    {
        _barHeight = barHeight;

        _track = new Border { CornerRadius = new CornerRadius(_barHeight / 2) };
        _fill = new Border
        {
            CornerRadius = new CornerRadius(_barHeight / 2),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Stretch,
        };

        Height = _barHeight;
        Cursor = Cursors.Hand;

        Children.Add(_track);
        Children.Add(_fill);

        _track.SetResourceReference(BackgroundProperty, "SliderTrackBrush");
        _fill.SetResourceReference(BackgroundProperty, _fillBrushKey);

        SizeChanged += (_, _) => UpdateFill();

        MouseLeftButtonDown += OnDown;
        MouseMove += OnMove;
        MouseLeftButtonUp += OnUp;
        LostMouseCapture += (_, _) => _dragging = false;
    }

    // ── 状态 ─────────────────────────────────────────────────────

    /// <summary>0–100。</summary>
    public double Percent { get; private set; }

    /// <summary>填充胶囊的颜色（主题资源 key）。亮度用暖橙、音量用蓝，跟图标同色，
    /// 低值时是一颗有颜色的圆球，而不是跟浅灰轨道糊在一起的白球。</summary>
    public string FillBrushKey
    {
        get => _fillBrushKey;
        init
        {
            _fillBrushKey = value;
            _fill.SetResourceReference(BackgroundProperty, value);
        }
    }

    /// <summary>按下是否直接跳到点击位置。音量条关掉它，点一下才好当静音开关用。</summary>
    public bool JumpOnClick { get; init; } = true;

    public bool Muted
    {
        get => _muted;
        set
        {
            _muted = value;
            _track.Opacity = value ? 0.55 : 1.0;
        }
    }

    /// <summary>拖动中（只改 UI）。</summary>
    public event Action<double>? Scrub;

    /// <summary>松手（写硬件）。</summary>
    public event Action<double>? Commit;

    /// <summary>按下又抬起、没有拖动。</summary>
    public event Action? Tap;

    public void SetPercent(double percent)
    {
        Percent = Math.Clamp(percent, 0, 100);
        UpdateFill();
    }

    private void UpdateFill()
    {
        double width = ActualWidth;
        if (width <= 0)
        {
            return;
        }

        // 低于 0.4% 直接不画；其余夹到"最小一个完整胶囊"——两端永远都是半圆，
        // 不会出现 2% 时"轨道上孤零零一颗小圆球"的形态
        if (Percent <= 0.4)
        {
            _fill.Visibility = Visibility.Hidden;
            return;
        }

        double fill = Math.Clamp(width * Percent / 100.0, _barHeight, width);
        _fill.Width = fill;
        _fill.Visibility = Visibility.Visible;
    }

    // ── 交互 ─────────────────────────────────────────────────────

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        // 必须吃掉：不 Handled 的话会冒泡到 Root 的窗口拖动，DragMove 是模态循环，
        // 会吞掉后续所有 MouseMove / MouseUp —— 横条就拖不动了
        e.Handled = true;
        Press(e.GetPosition(this).X);
    }

    private void OnMove(object sender, MouseEventArgs e) => Move(e.GetPosition(this).X);

    private void OnUp(object sender, MouseButtonEventArgs e) => Release();

    // Press / Move / Release 拆出来是为了自检能离屏走同一条交互路径，
    // 不用真的动鼠标 —— "自检绿但真机坏"的教训就出在这种地方

    internal void Press(double x)
    {
        _dragging = true;
        _moved = false;
        _dragStartX = x;
        CaptureMouse();

        if (JumpOnClick)
        {
            DragTo(x);
        }
    }

    internal void Move(double x)
    {
        if (!_dragging)
        {
            return;
        }

        if (Math.Abs(x - _dragStartX) > 3)
        {
            _moved = true;
        }

        DragTo(x);
    }

    internal void Release()
    {
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        ReleaseMouseCapture();
        Commit?.Invoke(Percent);

        if (!_moved)
        {
            Tap?.Invoke();
        }
    }

    private void DragTo(double x)
    {
        double width = ActualWidth;
        if (width <= 0)
        {
            return;
        }

        Percent = Math.Clamp(x / width * 100.0, 0, 100);
        UpdateFill();
        Scrub?.Invoke(Percent);
    }
}
