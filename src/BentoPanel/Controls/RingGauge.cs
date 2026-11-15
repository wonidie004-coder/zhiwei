using System.Windows;
using System.Windows.Media;

namespace BentoPanel.Controls;

/// <summary>
/// 环形仪表：底槽一整圈 + 进度弧，起点 12 点方向、顺时针，两端圆头。
/// 只画弧，中间的数字由外面叠一个 TextBlock——这样字重和字号能单独调。
/// </summary>
public sealed class RingGauge : FrameworkElement
{
    public static readonly DependencyProperty PercentProperty = DependencyProperty.Register(
        nameof(Percent), typeof(double), typeof(RingGauge),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
        nameof(Thickness), typeof(double), typeof(RingGauge),
        new FrameworkPropertyMetadata(5.5, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(
        nameof(Track), typeof(Brush), typeof(RingGauge),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(Brush), typeof(RingGauge),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Percent
    {
        get => (double)GetValue(PercentProperty);
        set => SetValue(PercentProperty, value);
    }

    public double Thickness
    {
        get => (double)GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }

    public Brush? Track
    {
        get => (Brush?)GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    public Brush? Progress
    {
        get => (Brush?)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public RingGauge()
    {
        SnapsToDevicePixels = true;
    }

    protected override Size MeasureOverride(Size availableSize) => new(
        double.IsNaN(Width) ? 56 : Width,
        double.IsNaN(Height) ? 56 : Height);

    protected override void OnRender(DrawingContext dc)
    {
        double side = Math.Min(ActualWidth, ActualHeight);
        if (side <= 4)
        {
            return;
        }

        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        double radius = (side - Thickness) / 2 - 1;
        var trackPen = new Pen(Track ?? Brushes.LightGray, Thickness);
        var arcPen = new Pen(Progress ?? Brushes.Black, Thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };

        dc.DrawEllipse(null, trackPen, center, radius, radius);

        double p = Math.Clamp(Percent, 0, 100) / 100.0;
        if (p <= 0.001)
        {
            return;
        }

        if (p >= 0.999)
        {
            dc.DrawEllipse(null, arcPen, center, radius, radius);
            return;
        }

        dc.DrawGeometry(null, arcPen, Arc(center, radius, p));
    }

    /// <summary>从 -90° 开始顺时针扫一圈的弧。</summary>
    private static Geometry Arc(Point c, double r, double fraction)
    {
        double sweep = 360 * fraction;
        var start = PointAt(c, r, -90);
        var end = PointAt(c, r, -90 + sweep);

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(start, false, false);
            ctx.ArcTo(end, new Size(r, r), 0, sweep > 180,
                SweepDirection.Clockwise, true, false);
        }

        geo.Freeze();
        return geo;
    }

    private static Point PointAt(Point c, double r, double degrees)
    {
        double rad = degrees * Math.PI / 180;
        return new Point(c.X + r * Math.Cos(rad), c.Y + r * Math.Sin(rad));
    }
}
