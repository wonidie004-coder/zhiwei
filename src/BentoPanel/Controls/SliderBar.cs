using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BentoPanel.Controls;

/// <summary>
/// 控制中心里的横向胶囊条：灰轨道 + 与轨道同高的填充（左端圆、右端直边）+ 左侧图标。
/// 拖动过程中只发 Scrub（改 UI），松手才发 Commit（写硬件）。
/// </summary>
public sealed class SliderBar : Grid
{
    private readonly Border _track;
    private readonly Border _fill;
    private readonly Icon _icon;
    private readonly IconKind _normalKind;
    private readonly IconKind _mutedKind;

    private bool _dragging;
    private bool _moved;
    private double _dragStartX;
    private bool _muted;

    public SliderBar(IconKind normalKind, IconKind mutedKind, double height = 70)
    {
        _normalKind = normalKind;
        _mutedKind = mutedKind;

        Height = height;
        Background = Brushes.Transparent; // 填充以外的空白区域也要能按下去

        double radius = height / 2;

        _track = new Border { CornerRadius = new CornerRadius(radius) };
        _track.SetResourceReference(Border.BackgroundProperty, "SliderTrackBrush");

        _fill = new Border
        {
            CornerRadius = new CornerRadius(radius, 0, 0, radius),
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 0,
            IsHitTestVisible = false,
        };
        _fill.SetResourceReference(Border.BackgroundProperty, "SliderFillBrush");

        _icon = new Icon(normalKind, height * 0.42)
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(height * 0.33, 0, 0, 0),
            IsHitTestVisible = false,
        };
        _icon.SetResourceReference(Icon.ForegroundProperty, "DataBlueBrush");

        Children.Add(_track);
        Children.Add(_fill);
        Children.Add(_icon);

        MouseLeftButtonDown += OnDown;
        MouseMove += OnMove;
        MouseLeftButtonUp += OnUp;
        LostMouseCapture += (_, _) => _dragging = false;
    }

    /// <summary>0–100。</summary>
    public double Percent { get; private set; }

    /// <summary>按下是否直接跳到点击位置。音量条关掉它，点一下才好当静音开关用。</summary>
    public bool JumpOnClick { get; init; } = true;

    private string _iconBrushKey = "DataBlueBrush";

    public string IconBrushKey
    {
        get => _iconBrushKey;
        set
        {
            _iconBrushKey = value;
            _icon.SetResourceReference(Icon.ForegroundProperty, Muted ? "DimBrush" : value);
        }
    }

    public bool Muted
    {
        get => _muted;
        set
        {
            _muted = value;
            _track.Opacity = value ? 0.78 : 1.0;
            _icon.Kind = value ? _mutedKind : _normalKind;
            _icon.SetResourceReference(Icon.ForegroundProperty, value ? "DimBrush" : IconBrushKey);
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
        ApplyFill();
    }

    /// <summary>只换显示，不动 Percent（写失败回滚时用）。</summary>
    public void PreviewPercent(double percent)
    {
        double w = ActualWidth;
        if (w > 0)
        {
            _fill.Width = Math.Max(0, Math.Min(w, w * Math.Clamp(percent, 0, 100) / 100.0));
        }
    }

    private void ApplyFill() => PreviewPercent(Percent);

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        ApplyFill();
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        _dragging = true;
        _moved = false;
        _dragStartX = e.GetPosition(this).X;
        CaptureMouse();

        if (JumpOnClick)
        {
            UpdateFromPoint(_dragStartX);
        }
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        double x = e.GetPosition(this).X;
        if (Math.Abs(x - _dragStartX) > 3)
        {
            _moved = true;
        }

        UpdateFromPoint(x);
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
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

    private void UpdateFromPoint(double x)
    {
        double w = ActualWidth;
        if (w <= 0)
        {
            return;
        }

        Percent = Math.Clamp(x / w * 100.0, 0, 100);
        ApplyFill();
        Scrub?.Invoke(Percent);
    }
}
