using System.Windows;
using System.Windows.Media;

namespace BentoPanel.Controls;

public enum IconKind
{
    Sun, Speaker, SpeakerOff, Wifi, WifiOff, Bt, BtOff,
    Cpu, Mem, Disk, Net, Bat, Clock, Display,
    Play, Pause, Win, Chart, Cloud, Check, Swap, Plus, Music,
    Layers, Card, Contrast, Bolt, Pin, Power, Close, Mic, MicOff, SoundWave,
    Sharp, Blur, Rain, Storm, Snow, Fog,
}

/// <summary>一条绘制指令：几何 + 是否填充 + 描边宽度（0 = 只填充）。</summary>
internal readonly record struct Prim(Geometry Geometry, bool Fill, double Stroke);

/// <summary>
/// 21 个图标全部手写在这张表里，统一 24 网格、2.4–3.2 粗笔画、端点转角全圆。
/// 颜色继承 Foreground，主题切换时靠 DynamicResource 跟着变，不重新构建任何东西。
/// </summary>
public sealed class Icon : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(IconKind), typeof(Icon),
        new FrameworkPropertyMetadata(IconKind.Clock, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = DependencyProperty.Register(
        nameof(Foreground), typeof(Brush), typeof(Icon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IconKind Kind
    {
        get => (IconKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public Brush? Foreground
    {
        get => (Brush?)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public Icon()
    {
        Width = 22;
        Height = 22;
        SnapsToDevicePixels = true;
    }

    public Icon(IconKind kind, double size = 22, string? tintResource = null) : this()
    {
        Kind = kind;
        Width = size;
        Height = size;

        if (tintResource is not null)
        {
            SetResourceReference(ForegroundProperty, tintResource);
        }
    }

    protected override Size MeasureOverride(Size availableSize) => new(
        double.IsNaN(Width) ? 24 : Width,
        double.IsNaN(Height) ? 24 : Height);

    protected override void OnRender(DrawingContext dc)
    {
        var brush = Foreground ?? Brushes.Black;
        double side = Math.Min(ActualWidth, ActualHeight);
        if (side <= 0)
        {
            return;
        }

        // 24 网格等比缩放到实际尺寸，永远从左上角对齐
        dc.PushTransform(new TranslateTransform(
            (ActualWidth - side) / 2, (ActualHeight - side) / 2));
        dc.PushTransform(new ScaleTransform(side / 24.0, side / 24.0));

        foreach (var prim in Table.For(Kind))
        {
            var pen = prim.Stroke > 0
                ? new Pen(brush, prim.Stroke)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                    LineJoin = PenLineJoin.Round,
                }
                : null;

            dc.DrawGeometry(prim.Fill ? brush : null, pen, prim.Geometry);
        }

        dc.Pop();
        dc.Pop();
    }
}

internal static class Table
{
    private static readonly Dictionary<IconKind, Prim[]> Cache = [];

    internal static Prim[] For(IconKind kind)
    {
        if (Cache.TryGetValue(kind, out var cached))
        {
            return cached;
        }

        var built = Build(kind);
        Cache[kind] = built;
        return built;
    }

    // ── 构造辅助 ─────────────────────────────────────────────────
    private static Prim Fill(string data) => new(Geometry.Parse(data), true, 0);

    private static Prim Stroke(string data, double width) => new(Geometry.Parse(data), false, width);

    /// <summary>实心 + 一圈同色描边：把尖角倒圆，粗看还是实心块。</summary>
    private static Prim Fat(string data, double width) => new(Geometry.Parse(data), true, width);

    private static Prim Circle(double cx, double cy, double r) =>
        new(new EllipseGeometry(new Point(cx, cy), r, r), true, 0);

    private static Prim CircleStroke(double cx, double cy, double r, double width) =>
        new(new EllipseGeometry(new Point(cx, cy), r, r), false, width);

    private static Prim Round(double x, double y, double w, double h, double r) =>
        new(new RectangleGeometry(new Rect(x, y, w, h), r, r), true, 0);

    private static Prim RoundStroke(double x, double y, double w, double h, double r, double width) =>
        new(new RectangleGeometry(new Rect(x, y, w, h), r, r), false, width);

    /// <summary>带镂空的实心块（EvenOdd），用来画内存条、硬盘这类"块面里挖槽"的形。</summary>
    private static Prim Holes(params Geometry[] parts)
    {
        var group = new GeometryGroup { FillRule = FillRule.EvenOdd };
        foreach (var p in parts)
        {
            group.Children.Add(p);
        }

        return new Prim(group, true, 0);
    }

    private static Geometry RectG(double x, double y, double w, double h, double r = 0) =>
        new RectangleGeometry(new Rect(x, y, w, h), r, r);

    private static Prim[] Build(IconKind kind) => kind switch
    {
        IconKind.Plus =>
        [
            Stroke("M12 5.2v13.6M5.2 12h13.6", 2.8),
        ],

        IconKind.Music =>
        [
            Fat("M9.2 18.2a2.6 2.6 0 1 1-3.6-2.4 2.6 2.6 0 0 1 3.6 2.4z", 0.6),
            Fat("M19.4 15.6a2.6 2.6 0 1 1-3.6-2.4 2.6 2.6 0 0 1 3.6 2.4z", 0.6),
            Stroke("M9.2 18.2V6.4l10.2-2.2v11.4", 2.4),
        ],

        // 太阳：实心内芯 + 八条等距短射线，射线离芯远一点、端头全圆，缩到 25px 也不糊成一团
        IconKind.Sun =>
        [
            Circle(12, 12, 4.55),
            Stroke("M12 2.2v2.95M12 18.85v2.95M2.2 12h2.95M18.85 12h2.95", 2.0),
            Stroke("M5.12 5.12l2.08 2.08M16.8 16.8l2.08 2.08M18.88 5.12l-2.08 2.08M7.2 16.8l-2.08 2.08", 2.0),
        ],

        // 喇叭：一条闭合路径（箱体 + 锥口），Fat 把尖角磨圆；两道弧分别对应中/远场音量
        IconKind.Speaker =>
        [
            Fat("M11.5 4.85 6.75 8.75H3.3a1 1 0 0 0-1 1v4.5a1 1 0 0 0 1 1h3.45l4.75 3.9z", 0.9),
            Stroke("M14.4 9.05a4.35 4.35 0 0 1 0 5.9", 2.05),
            Stroke("M17.2 6.3a8.2 8.2 0 0 1 0 11.4", 2.05),
        ],

        IconKind.SpeakerOff =>
        [
            Fat("M11.5 4.85 6.75 8.75H3.3a1 1 0 0 0-1 1v4.5a1 1 0 0 0 1 1h3.45l4.75 3.9z", 0.9),
            Stroke("M14.6 9.5l5.3 5M19.9 9.5l-5.3 5", 2.05),
        ],

        IconKind.Wifi =>
        [
            Stroke("M2.5 8.9A13.7 13.7 0 0 1 21.5 8.9", 3.2),
            Stroke("M6.2 13.1A8.3 8.3 0 0 1 17.8 13.1", 3.2),
            Circle(12, 18.4, 2.3),
        ],

        IconKind.WifiOff =>
        [
            Stroke("M2.5 8.9A13.7 13.7 0 0 1 21.5 8.9", 3.2),
            Stroke("M6.2 13.1A8.3 8.3 0 0 1 17.8 13.1", 3.2),
            Circle(12, 18.4, 2.3),
            Stroke("M3.4 3.4l17.2 17.2", 2.4),
        ],

        IconKind.Bt =>
        [
            Stroke("M12 2.6v18.8M12 2.6l5.6 5.2L6.4 17M12 21.4l5.6-5.2L6.4 7.8", 2.9),
        ],

        IconKind.BtOff =>
        [
            Stroke("M12 2.6v18.8M12 2.6l5.6 5.2L6.4 17M12 21.4l5.6-5.2L6.4 7.8", 2.7),
            Stroke("M3.6 3.6l16.8 16.8", 2.3),
        ],

        // 芯片：外框 + 内核 + 八根引脚。外框收小、引脚放长，22px 下才看得出是"带引脚的芯片"
        IconKind.Cpu =>
        [
            RoundStroke(5.4, 5.4, 13.2, 13.2, 3, 2.6),
            Round(9.1, 9.1, 5.8, 5.8, 1.8),
            Stroke("M9.2 5.4V1.9M14.8 5.4V1.9M9.2 18.6v3.5M14.8 18.6v3.5M5.4 9.2H1.9M5.4 14.8H1.9M18.6 9.2h3.5M18.6 14.8h3.5", 2.0),
        ],

        // 内存条：横长条 + 底下一排金手指缺口（竖槽那版看着像骰子）
        IconKind.Mem =>
        [
            Holes(
                RectG(2.4, 6.9, 19.2, 9.9, 2.3),
                RectG(4.8, 14.2, 1.5, 2.6, 0.4),
                RectG(7.9, 14.2, 1.5, 2.6, 0.4),
                RectG(11, 14.2, 1.5, 2.6, 0.4),
                RectG(14.1, 14.2, 1.5, 2.6, 0.4),
                RectG(17.2, 14.2, 1.5, 2.6, 0.4)),
        ],

        // 硬盘：壳体 + 一条内容线 + 指示灯（原来的"盘片套盘片"缩到 22px 像个摄像头）
        IconKind.Disk =>
        [
            RoundStroke(2.9, 4.1, 18.2, 15.8, 3.4, 2.5),
            Stroke("M6.9 14.6h6.1", 2.2),
            Circle(17.2, 14.6, 1.55),
        ],

        // 上下双箭头：杆 3.4 宽，箭头 8.6 × 6.1，两杆中心距 7.2
        IconKind.Net =>
        [
            Round(6.7, 4.4, 3.4, 11.6, 1.7),
            Fat("M8.4 21.2 4.1 15.1h8.6z", 1.1),
            Round(13.9, 8, 3.4, 11.6, 1.7),
            Fat("M15.6 2.8 19.9 8.9h-8.6z", 1.1),
        ],

        IconKind.Bat =>
        [
            RoundStroke(2.3, 7.1, 16.8, 9.8, 3, 2.4),
            Stroke("M21.3 10.3v3.4", 2.4),
            Round(5, 9.8, 7.2, 4.4, 1.5),
        ],

        IconKind.Clock =>
        [
            CircleStroke(12, 12, 8.7, 2.7),
            Stroke("M12 7v5.2l3.4 2", 2.4),
        ],

        IconKind.Display =>
        [
            RoundStroke(2.5, 4.4, 19, 12.6, 3, 2.5),
            Stroke("M8.6 20.4h6.8", 2.4),
            Stroke("M12 17v3.2", 2.4),
        ],

        IconKind.Play => [Fat("M7.9 4.7l11 6.6c.6.4.6 1 0 1.4l-11 6.6c-.6.4-1.4-.1-1.4-.7V5.4c0-.6.8-1.1 1.4-.7z", 1.2)],

        IconKind.Pause =>
        [
            Round(6.3, 4.6, 4.1, 14.8, 2),
            Round(13.6, 4.6, 4.1, 14.8, 2),
        ],

        IconKind.Win =>
        [
            Round(2.9, 2.9, 8.1, 8.1, 2.3),
            Round(13, 2.9, 8.1, 8.1, 2.3),
            Round(2.9, 13, 8.1, 8.1, 2.3),
            Round(13, 13, 8.1, 8.1, 2.3),
        ],

        IconKind.Chart =>
        [
            Round(2.8, 12.6, 4.3, 8.6, 2.1),
            Round(9.9, 7.8, 4.3, 13.4, 2.1),
            Round(17, 2.8, 4.3, 18.4, 2.1),
        ],

        IconKind.Cloud =>
        [
            Circle(7.4, 14.4, 3.6),
            Circle(12.6, 12.6, 4.7),
            Circle(17.4, 15.2, 3.1),
            Round(4.6, 14.2, 15.8, 4.6, 2.3),
        ],

        IconKind.Check =>
        [
            RoundStroke(3.4, 3.4, 17.2, 17.2, 5, 2.6),
            Stroke("M7.8 12.3l2.9 2.9 5.6-5.9", 2.6),
        ],

        IconKind.Swap =>
        [
            Fill("M3.1 6.3h10.9v2.9H3.1z"),
            Fill("M14 4.4l6.7 3.35L14 11.1z"),
            Fill("M20.9 14.8H10v2.9h10.9z"),
            Fill("M10 12.9l-6.7 3.35L10 19.6z"),
        ],

        // ── 右键菜单用 ──────────────────────────────────────────
        // 三层叠片
        IconKind.Layers =>
        [
            Stroke("M12 3.1 20.6 7.6 12 12.1 3.4 7.6z", 2.2),
            Stroke("M3.4 12 12 16.5 20.6 12", 2.2),
            Stroke("M3.4 16.4 12 20.9 20.6 16.4", 2.2),
        ],

        // 卡片：圆角矩形 + 一条分割线 + 一小段内容线
        IconKind.Card =>
        [
            RoundStroke(2.6, 4.5, 18.8, 15, 3.4, 2.3),
            Stroke("M2.9 9.5h18.2", 2.2),
            Stroke("M6.4 13.9h5.4", 2.2),
        ],

        // 明暗对比：圆 + 右半实心
        IconKind.Contrast =>
        [
            CircleStroke(12, 12, 8.6, 2.3),
            Fill("M12 3.4a8.6 8.6 0 0 1 0 17.2z"),
        ],

        // 闪电：开机自启
        IconKind.Bolt =>
        [
            Fat("M13.6 2.2 5.1 13.5h5.2l-.9 8.3 8.7-11.6h-5.4z", 0.9),
        ],

        // 图钉：竖直那颗，比斜放的更认得出来
        IconKind.Pin =>
        [
            Fat("M8.5 2.7h7v5.1l2.6 2.5v2.1H5.9V10.3l2.6-2.5z", 0.8),
            Stroke("M12 12.4v9", 2.4),
        ],

        // 电源：一竖 + 一个开口朝上的弧
        IconKind.Power =>
        [
            Stroke("M12 2.7v8.2", 2.4),
            Stroke("M7.4 5.9A7.5 7.5 0 1 0 16.6 5.9", 2.4),
        ],

        // 关闭 ✕：两条交叉线
        IconKind.Close =>
        [
            Stroke("M6 6l12 12M18 6L6 18", 2.6),
        ],

        // 麦克风：胶囊机身 + 收音网 + 支架弧 + 底座
        IconKind.Mic =>
        [
            Round(8.2, 3.4, 7.6, 12.6, 3.8),
            Stroke("M12 11.6v3.2", 2.2),
            Stroke("M5.6 12.6a6.4 6.4 0 0 0 12.8 0", 2.2),
            Stroke("M12 19v2.6", 2.2),
        ],

        // 麦克风静音：机身 + 一道斜杠
        IconKind.MicOff =>
        [
            Round(8.2, 3.4, 7.6, 12.6, 3.8),
            Stroke("M12 11.6v3.2", 2.2),
            Stroke("M5.6 12.6a6.4 6.4 0 0 0 12.8 0", 2.2),
            Stroke("M12 19v2.6", 2.2),
            Stroke("M4 4l16 16", 2.4),
        ],

        // 声波/电平：四根由矮到高的圆头竖条，像实时电平表，一眼看出"声音大小"
        IconKind.SoundWave =>
        [
            Round(4.2, 11.6, 3.2, 4.6, 1.6),
            Round(9.2, 8.4, 3.2, 7.8, 1.6),
            Round(14.2, 5.2, 3.2, 11, 1.6),
            Round(19.2, 2.8, 3.2, 13.4, 1.6),
        ],

        // 清晰：一个实心圆点，表示对焦准确、边缘锐利
        IconKind.Sharp =>
        [
            Circle(12, 12, 5.4),
        ],

        // 模糊：三个由大到小横向排开的点，像光斑逐渐散焦虚化（左清晰 → 右模糊）。
        // 尺寸差拉小，保证最小点在 16px 小图标下也看得清
        IconKind.Blur =>
        [
            Circle(6.8, 12, 2.8),
            Circle(12.4, 12, 2.3),
            Circle(17.4, 12, 1.8),
        ],

        // 雨：云（上半）+ 三条斜雨丝（下半）
        IconKind.Rain =>
        [
            Circle(7.6, 9.6, 3.4),
            Circle(12.4, 7.8, 4.4),
            Circle(17, 10.2, 3.0),
            Round(4.8, 9.4, 15.4, 4.4, 2.2),
            Stroke("M8.6 16.4l-1.6 3.4M12.6 16.4l-1.6 3.4M16.6 16.4l-1.6 3.4", 2.0),
        ],

        // 雷雨：云 + 一道折线闪电
        IconKind.Storm =>
        [
            Circle(7.6, 9.6, 3.4),
            Circle(12.4, 7.8, 4.4),
            Circle(17, 10.2, 3.0),
            Round(4.8, 9.4, 15.4, 4.4, 2.2),
            Fat("M13 14.6l-3.4 5h2.3l-.7 3 3.7-5.2h-2.3z", 0.6),
        ],

        // 雪：云 + 三个小雪点
        IconKind.Snow =>
        [
            Circle(7.6, 9.6, 3.4),
            Circle(12.4, 7.8, 4.4),
            Circle(17, 10.2, 3.0),
            Round(4.8, 9.4, 15.4, 4.4, 2.2),
            Circle(9, 17.8, 1.3),
            Circle(13.4, 18.8, 1.3),
            Circle(17.2, 17.2, 1.3),
        ],

        // 雾：三条水平云雾线（中间略短，层次感）
        IconKind.Fog =>
        [
            Stroke("M5.5 8.6h13", 2.4),
            Stroke("M4.5 13h15", 2.4),
            Stroke("M7 17.4h10", 2.4),
        ],

        _ => [Circle(12, 12, 6)],
    };
}
