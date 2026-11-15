using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using BentoPanel.Controls;
using BentoPanel.Services;

namespace BentoPanel.Cards;

/// <summary>点待办卡的 "+" 弹出来的小输入框：回车即添加，加完自动收起。</summary>
internal static class TodoEditor
{
    public static FrameworkElement Build(Action onChanged)
    {
        var title = new TextBlock { Text = "添加待办", FontSize = 13, FontWeight = FontWeights.Medium };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        var input = new TextBox
        {
            FontSize = 12.5,
            Padding = new Thickness(8, 6, 8, 6),
            Margin = new Thickness(0, 10, 0, 0),
            BorderThickness = new Thickness(1),
            Background = Brushes.Transparent,
            MaxLength = 60,
        };
        input.SetResourceReference(Control.ForegroundProperty, "TextBrush");
        input.SetResourceReference(Control.BorderBrushProperty, "CardBorderBrush");

        var hint = Kit.Sub("回车添加，Esc 取消");
        hint.Margin = new Thickness(0, 8, 0, 0);

        var panel = new StackPanel { Width = 248 };
        panel.Children.Add(title);
        panel.Children.Add(input);
        panel.Children.Add(hint);

        bool Submit()
        {
            var text = input.Text?.Trim();
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            TodoStore.Add(text);
            input.Clear();
            onChanged();

            // 关掉浮层：谁开的谁关，这里通过焦点交给主窗口来触发 Deactivated
            Application.Current.MainWindow?.Activate();
            return true;
        }

        input.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Submit();
            }
        };

        input.Loaded += (_, _) => input.Focus();
        return panel;
    }
}
