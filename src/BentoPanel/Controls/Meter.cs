using System.Windows;
using System.Windows.Media;

namespace BentoPanel.Controls;

/// <summary>
/// 横向占用条：灰轨道 + 同色填充，两端都是圆头。
/// 只画不测，宽度由父容器给（放进 Grid 才拉得开）。
/// </summary>
public sealed class Meter : FrameworkElement
{
    public static readonly DependencyProperty PercentProperty = DependencyProperty.Register(
        nameof(Percent), typeof(double), typeof(Meter),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(
        nameof(Track), typeof(Brush), typeof(Meter),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(Meter),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Percent
    {
        get => (double)GetValue(PercentProperty);
        set => SetValue(PercentProperty, value);
    }

    public Brush? Track
    {
        get => (Brush?)GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;

        if (w <= 0.5 || h <= 0.5)
        {
            return;
        }

        double r = h / 2;
        dc.DrawRoundedRectangle(Track, null, new Rect(0, 0, w, h), r, r);

        double pct = Math.Clamp(Percent, 0, 100) / 100.0;
        if (pct <= 0 || Fill is null)
        {
            return;
        }

        // 填充至少保留一个圆的宽度，0.4% 也要看得出"有一点点"
        double fw = Math.Max(h, w * pct);
        fw = Math.Min(fw, w);
        dc.DrawRoundedRectangle(Fill, null, new Rect(0, 0, fw, h), r, r);
    }
}
