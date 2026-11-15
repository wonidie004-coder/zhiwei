using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using BentoPanel.Controls;

namespace BentoPanel;

/// <summary>
/// 卡片管理的独立窗口：无边框、透明，停靠到主屏幕最右侧的壁纸空白区。
/// 不用面板内浮层，因为浮层画在面板自己的 Canvas 上、ClipToBounds 裁掉溢出，
/// 物理上出不了面板 760 的宽度 —— 卡片管理要到屏幕右侧，必须开自己的窗口。
/// 主题色走 Application.Resources（Themes.Apply 全局挂资源），这里 DynamicResource 直接拿到。
/// </summary>
internal sealed class CardManagerWindow : Window
{
    private readonly MainWindow _owner;

    public CardManagerWindow(MainWindow owner, Func<string, bool> visible, Action<string> toggle)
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

        // 外壳：跟面板内浮层同款圆角 + 阴影
        var shell = new Border
        {
            CornerRadius = new CornerRadius(20),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16, 14, 16, 15),
            Child = CardManager.Build(visible, toggle, Close),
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

        // 尺寸先量出来，再落位 + 显式设窗口宽高（不靠 SizeToContent，避免宽度塌陷成窄条）
        shell.Measure(new Size(CardManager.Width, double.PositiveInfinity));
        double height = shell.DesiredSize.Height + 2; // 边框 1px 上下
        Width = CardManager.Width;
        Height = height;

        // 用物理像素坐标定位：贴看板左/右的空旷侧、跟看板顶部对齐。
        // 双屏 per-monitor DPI 下，直接拿 DIP 相减会错位，必须走 Win32 物理坐标。
        var (left, top) = ScreenDock.DockBeside(owner, CardManager.Width, height);

        Left = left;
        Top = top;

        // 关闭自己时，别让程序跟着退（ShutdownMode=OnMainWindowClose，只认主窗口）
        Closing += (_, _) => Owner = null;
    }

    /// <summary>主窗口关掉时，跟着关，避免留下孤儿窗口。</summary>
    internal void OnOwnerClosing() => Close();
}
