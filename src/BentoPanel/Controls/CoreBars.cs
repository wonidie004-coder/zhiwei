using System.Windows;
using System.Windows.Media;

namespace BentoPanel.Controls;

/// <summary>
/// 每核占用的一排小竖条。条数 = 逻辑核数，宽度平均分（不写死 4px，换台机器 32 线程也排得下）。
/// 越忙的核越饱和：高度 6%–100%，同时透明度 0.30→1.00。
/// </summary>
public sealed class CoreBars : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(double[]), typeof(CoreBars),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(CoreBars),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public double[]? Values
    {
        get => (double[]?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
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
        var values = Values;

        if (w <= 0.5 || h <= 0.5 || values is null || values.Length == 0)
        {
            return;
        }

        int n = values.Length;

        // 条多的时候间距必须收窄，不然整排会被切成虚线
        double gap = Math.Clamp(w / n * 0.24, 1.2, 2.6);
        double barWidth = (w - gap * (n - 1)) / n;

        if (barWidth < 1)
        {
            gap = 0;
            barWidth = w / n;
        }

        double radius = Math.Min(1.5, barWidth / 2);
        const double baseline = 2;

        // 一条贯通的底线：核全空闲时看到的是一条线，而不是一串点
        dc.PushOpacity(0.16);
        dc.DrawRoundedRectangle(Fill, null, new Rect(0, h - baseline, w, baseline), 1, 1);
        dc.Pop();

        for (int i = 0; i < n; i++)
        {
            double x = i * (barWidth + gap);
            if (x + barWidth > w + 0.5)
            {
                break;
            }

            double t = Math.Clamp(values[i], 0, 100) / 100.0;

            // 跟底线一样高就不画了：否则 28 根 2px 的小方块会连成一串虚线
            if (h * t <= baseline + 0.5)
            {
                continue;
            }

            double bh = h * t;

            dc.PushOpacity(0.34 + 0.66 * t);
            dc.DrawRoundedRectangle(Fill, null, new Rect(x, h - bh, barWidth, bh), radius, radius);
            dc.Pop();
        }
    }
}
