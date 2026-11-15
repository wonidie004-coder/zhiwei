using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using BentoPanel.Controls;

namespace BentoPanel;

/// <summary>
/// 毛玻璃透明度调节的独立窗口：无边框、透明，停靠在看板正下方、紧贴底边。
/// 跟卡片管理一样，浮层画在面板 Canvas 上会被 ClipToBounds 裁掉、出不了面板底边，
/// 所以要"在面板下方"就得开自己的窗口。
/// 失焦即关（Deactivated），行为像一个下拉面板。
/// </summary>
internal sealed class OpacityWindow : Window
{
    private readonly MainWindow _owner;
    private bool _closedByOwner;

    public OpacityWindow(MainWindow owner, Action<double> onCommit)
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

        // 外壳：圆角 + 阴影，内容用 Flyouts.OpacityPanel（横向长条）
        var shell = new Border
        {
            CornerRadius = new CornerRadius(20),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16, 12, 16, 12),
            Child = Controls.Flyouts.OpacityPanel(onCommit),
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

        Content = shell;

        shell.Measure(new Size(Controls.Flyouts.Width, double.PositiveInfinity));
        double height = shell.DesiredSize.Height + 2;
        Width = Controls.Flyouts.Width;
        Height = height;

        // 用物理像素坐标定位：贴看板正下方、跟看板左边缘对齐，放不下翻到上方。
        var (left, top) = ScreenDock.DockBelow(owner, Controls.Flyouts.Width, height);

        Left = left;
        Top = top;

        // 失焦即关（点别处、点看板都关）
        Deactivated += (_, _) =>
        {
            if (!_closedByOwner)
            {
                Close();
            }
        };

        // 关闭自己时，别让程序跟着退
        Closing += (_, _) => Owner = null;
    }

    internal void OnOwnerClosing()
    {
        _closedByOwner = true;
        Close();
    }
}
