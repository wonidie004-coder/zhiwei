using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace BentoPanel.Controls;

internal enum OverlayMotion
{
    /// <summary>贴着被点的卡片长出来（亮度、音量、卡片管理）。</summary>
    Anchor,

    /// <summary>从面板底部升到正中（代办这类"填完就走"的编辑框）。</summary>
    Rise,
}

/// <summary>浮层在面板里的停靠方式：默认按锚点定位；Right = 贴面板右侧；Bottom = 贴面板底部。</summary>
internal enum OverlayDock
{
    None,
    Right,
    Bottom,
}

/// <summary>
/// 面板内浮层。不开新窗口，直接画在面板自己的画布上。
/// 这样物理上不可能跑到副屏、没有 DPI 换算、没有整窗半透明穿帮，圆角也跟着面板走。
/// 两种动效：
///   Anchor —— 贴着被点的卡片弹出，缩放原点是那张卡的中心，果冻 0.80 → 1.055 → 0.988 → 1.00；
///   Rise   —— 从面板底部升到中间，300ms 回弹。
/// </summary>
internal sealed class Overlay
{
    private const double Edge = 14;      // 浮层离面板边缘的最小距离
    private const double GapToCard = 10; // 与被点卡片的间距

    private readonly FrameworkElement _layer;
    private readonly Border _scrim;
    private readonly Canvas _canvas;

    private Border? _shell;
    private FrameworkElement? _anchor;
    private double _shellW;
    private double _shellH;
    private bool _open;
    private bool _closing;

    /// <summary>卡片视图是静态工厂造的，拿不到窗口实例，走这个入口找当前浮层。</summary>
    internal static Overlay? Current { get; set; }

    internal Overlay(FrameworkElement layer, Border scrim, Canvas canvas)
    {
        _layer = layer;
        _scrim = scrim;
        _canvas = canvas;

        _scrim.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            Hide();
        };
    }

    /// <summary>当前是否有浮层开着（自检用）。</summary>
    internal bool IsOpen => _open;

    /// <summary>当前浮层的落点与尺寸（自检用）。</summary>
    internal Rect ShellBounds => _shell is null || _shellW <= 0
        ? Rect.Empty
        : new Rect(Canvas.GetLeft(_shell), Canvas.GetTop(_shell), _shellW, _shellH);

    internal string? AnchorTag => _anchor?.Tag as string;

    /// <summary>当前缩放（自检用：果冻动画跑完之后必须是 1.0）。</summary>
    internal double ShellScale => (_shell?.RenderTransform as ScaleTransform)?.ScaleX ?? 1;

    /// <summary>当前用的是哪种动效：jelly（贴卡片）/ rise（从底部升）/ none。</summary>
    internal string MotionName => _shell?.RenderTransform switch
    {
        ScaleTransform => "jelly",
        TranslateTransform => "rise",
        _ => "none",
    };

    /// <summary>点同一张卡 = 收起；点别的卡 = 换内容。</summary>
    internal void Toggle(FrameworkElement anchor, Func<FrameworkElement> build, double width,
        OverlayMotion motion = OverlayMotion.Anchor)
    {
        if (_open && ReferenceEquals(_anchor, anchor))
        {
            Hide();
            return;
        }

        Show(anchor, build, width, motion);
    }

    internal void Show(FrameworkElement anchor, Func<FrameworkElement> build, double width,
        OverlayMotion motion = OverlayMotion.Anchor, OverlayDock dock = OverlayDock.None)
    {
        // 上一轮"收起"动画还没播完就又要开，直接把残留元素撤掉，别叠两个
        DropShell();

        // 这一层常驻可见（折叠时算出来的祖先坐标是错的），靠 IsHitTestVisible 控制吃不吃鼠标
        _layer.IsHitTestVisible = true;

        var content = build();

        var shell = new Border
        {
            Width = width,
            CornerRadius = new CornerRadius(20),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16, 14, 16, 15),
            Child = content,
            Effect = new DropShadowEffect
            {
                BlurRadius = 20,
                ShadowDepth = 5,
                Direction = 270,
                Opacity = 0.14,
                Color = Colors.Black,
            },
        };

        shell.SetResourceReference(Border.BackgroundProperty, "SunkenBrush");
        shell.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");

        shell.Measure(new Size(width, double.PositiveInfinity));
        double height = shell.DesiredSize.Height;
        _shellW = width;
        _shellH = height;

        var (left, top) = Place(anchor, width, height, motion, dock);

        Canvas.SetLeft(shell, left);
        Canvas.SetTop(shell, top);
        Panel.SetZIndex(shell, 10);
        _canvas.Children.Add(shell);

        _shell = shell;
        _anchor = anchor;
        _open = true;
        _closing = false;

        FadeScrim(0, 1, 180);

        if (motion == OverlayMotion.Rise)
        {
            PlayRise(shell, top);
        }
        else
        {
            PlayJelly(shell, anchor, left, top, width, height);
        }
    }

    internal void Hide()
    {
        if (!_open || _closing)
        {
            return;
        }

        _closing = true;
        _open = false;

        var shell = _shell;
        if (shell is null)
        {
            DropShell();
            return;
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(shell.Opacity, 0, TimeSpan.FromMilliseconds(130));
        fade.Completed += (_, _) =>
        {
            if (!_open)
            {
                DropShell();
            }
        };

        if (shell.RenderTransform is ScaleTransform scale)
        {
            var shrink = new DoubleAnimation(scale.ScaleX, 0.92, TimeSpan.FromMilliseconds(130)) { EasingFunction = ease };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, shrink);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, shrink);
        }
        else if (shell.RenderTransform is TranslateTransform slide)
        {
            // 从底部升上来的那种，收的时候原路沉回去
            slide.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(0, 24, TimeSpan.FromMilliseconds(130)) { EasingFunction = ease });
        }

        shell.BeginAnimation(UIElement.OpacityProperty, fade);

        FadeScrim(1, 0, 150);
    }

    /// <summary>Esc：先把浮层收掉，收掉之后再按 Esc 才是别的行为。</summary>
    internal bool HandleEscape()
    {
        if (!_open)
        {
            return false;
        }

        Hide();
        return true;
    }

    // ── 落位 ─────────────────────────────────────────────────────

    /// <summary>
    /// Anchor：贴在被点卡片的下方，左右跟卡片同侧对齐（左边的卡向左展开、右边的卡向右展开），
    ///         下方放不下就翻到上方，上下都放不下就贴面板底。
    /// Rise：水平居中、垂直居中，从下面升上来。
    /// 两种情况都会夹进面板边距里，所以贴着边界的卡也不会把浮层顶出去。
    /// </summary>
    private (double Left, double Top) Place(FrameworkElement anchor, double width, double height, OverlayMotion motion, OverlayDock dock)
    {
        double panelW = _layer.ActualWidth > 0 ? _layer.ActualWidth : 760;
        double panelH = _layer.ActualHeight > 0 ? _layer.ActualHeight : 840;

        if (dock == OverlayDock.Right)
        {
            // 贴面板右侧内侧，垂直居中。太高就贴顶。
            double dockLeft = Math.Max(Edge, panelW - width - Edge);
            double dockTop = Math.Max(Edge, (panelH - height) / 2);
            return (dockLeft, dockTop);
        }

        if (dock == OverlayDock.Bottom)
        {
            // 贴面板底部内侧，水平居中。
            double dockLeft = Math.Max(Edge, (panelW - width) / 2);
            double dockTop = Math.Max(Edge, panelH - height - Edge);
            return (dockLeft, dockTop);
        }

        if (motion == OverlayMotion.Rise)
        {
            double cx = (panelW - width) / 2;
            double cy = (panelH - height) / 2;

            if (height > panelH - 2 * Edge)
            {
                cy = Edge;
            }

            return (Math.Max(Edge, cx), Math.Max(Edge, cy));
        }

        Rect card = BoundsOf(anchor);

        // 横向先对齐卡片中心；会顶出面板时就改成"右沿贴卡片右沿"，再不行才夹到边距。
        // 一直夹到面板右边的话，最右列的卡浮层会离卡片很远，看着不像从那张卡上弹出来的。
        double left = card.X + card.Width / 2 - width / 2;

        if (left + width > panelW - Edge)
        {
            left = card.X + card.Width - width;
        }

        if (left < Edge)
        {
            left = card.X;
        }

        left = Math.Clamp(left, Edge, Math.Max(Edge, panelW - width - Edge));

        double below = card.Bottom + GapToCard;
        double above = card.Top - height - GapToCard;

        double top;
        if (below + height <= panelH - Edge)
        {
            top = below;
        }
        else if (above >= Edge)
        {
            top = above;
        }
        else
        {
            // 上下都不够：贴着面板底部内侧，至少完整可见
            top = Math.Max(Edge, panelH - height - Edge);
        }

        return (left, top);
    }

    private Rect BoundsOf(FrameworkElement element)
    {
        // 卡片都挂在 Board 这个 Canvas 上，Canvas.Left/Top 就是最终坐标 —— 直接读它，
        // 比 TransformToAncestor 稳，也不会因为某一层折叠着就算出 (0,0)。
        if (element.Parent is Canvas canvas)
        {
            double left = Canvas.GetLeft(element);
            double top = Canvas.GetTop(element);

            if (!double.IsNaN(left) && !double.IsNaN(top))
            {
                _ = canvas;
                return new Rect(left, top, element.Width, element.Height);
            }
        }

        try
        {
            Point origin = element.TransformToAncestor(_layer).Transform(new Point(0, 0));
            return new Rect(origin.X, origin.Y, element.ActualWidth, element.ActualHeight);
        }
        catch (InvalidOperationException)
        {
            // 元素还没进可视化树（极少见），退回面板左上角
            return new Rect(Edge, Edge, element.ActualWidth, element.ActualHeight);
        }
    }

    // ── 动画 ─────────────────────────────────────────────────────

    private void PlayJelly(Border shell, FrameworkElement anchor, double left, double top, double width, double height)
    {
        Rect card = BoundsOf(anchor);

        // 原点 = 卡片中心在浮层里的归一化坐标；卡片在浮层外时夹到边缘，视觉上仍是"从卡片那侧长出来"
        double originX = Math.Clamp((card.X + card.Width / 2 - left) / width, 0, 1);
        double originY = Math.Clamp((card.Y + card.Height / 2 - top) / height, 0, 1);

        var scale = new ScaleTransform(0.80, 0.80);
        shell.RenderTransformOrigin = new Point(originX, originY);
        shell.RenderTransform = scale;

        var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        var easeInOut = new CubicEase { EasingMode = EasingMode.EaseInOut };

        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Jelly(easeOut, easeInOut));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Jelly(easeOut, easeInOut));

        shell.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
    }

    /// <summary>从面板底部升到中间：位移 + 轻微放大回弹，300ms。</summary>
    private void PlayRise(Border shell, double top)
    {
        double panelH = _layer.ActualHeight > 0 ? _layer.ActualHeight : 840;
        double from = Math.Clamp(panelH - top, 60, 190);

        var slide = new TranslateTransform(0, from);
        shell.RenderTransform = slide;
        shell.RenderTransformOrigin = new Point(0.5, 1);

        var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.22 };
        slide.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(300)) { EasingFunction = ease });

        shell.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
    }

    /// <summary>0.80 →(冲到) 1.055 →(回落过头) 0.988 → 1.00，全程 270ms。</summary>
    private static DoubleAnimationUsingKeyFrames Jelly(CubicEase easeOut, CubicEase easeInOut)
    {
        var animation = new DoubleAnimationUsingKeyFrames();

        animation.KeyFrames.Add(new EasingDoubleKeyFrame(0.80, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(1.055, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(155)), easeOut));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(0.988, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(212)), easeInOut));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(270)), easeOut));

        return animation;
    }

    private void FadeScrim(double from, double to, int ms)
    {
        var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };

        animation.Completed += (_, _) =>
        {
            if (to <= 0 && !_open)
            {
                _layer.IsHitTestVisible = false;
                _scrim.Opacity = 0;
            }
        };

        _scrim.BeginAnimation(UIElement.OpacityProperty, animation);
    }

    private void DropShell()
    {
        _canvas.Children.Clear();
        _shell = null;
        _anchor = null;
        _shellW = 0;
        _shellH = 0;
        _open = false;
        _closing = false;
        // 层的显隐交给 FadeScrim 的动画回调：这里直接收会跟淡出抢，视觉上闪一下
    }
}
